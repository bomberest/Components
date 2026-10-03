using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow : EditorWindow
    {
        [SerializeField] private MonoScript _script;
        [SerializeField] private string _containerPath;
        [SerializeField] private string _query = "";
        [SerializeField] private List<Object> _selected = new List<Object>();
        private readonly List<Object> _assets = new List<Object>();
        private readonly List<Object> _visible = new List<Object>();
        private readonly HashSet<CellBinding> _cells = new HashSet<CellBinding>();
        private MultiColumnListView _table;
        private ScrollView _details;
        [SerializeField] private bool _pinAssetNames = true;
        private VisualElement _pinnedNames;
        private VisualElement _pinnedHeader;
        private readonly Dictionary<Label, Label> _pinnedRows = new Dictionary<Label, Label>();
        private VisualElement _componentGroups;
        private readonly Dictionary<Type, Label> _groupLabels = new Dictionary<Type, Label>();
        private bool _groupLayoutQueued;
        private readonly List<Label> _groupSegments = new List<Label>();
        private VisualElement _cellEditor;
        private VisualElement _tableFeedback;
        private TwoPaneSplitView _split;
        [SerializeField] private bool _showInspector;
        private Button _inspectorToggle;
        private readonly Dictionary<string, ComponentTableCell> _columnFields = new Dictionary<string, ComponentTableCell>();
        private Label _summary;
        private Label _filterHint;
        private HelpBox _message;
        private PopupField<string> _containers;
        private PopupField<MonoScript> _assetTypes;
        private bool _assetTypesDirty = true;
        private List<MonoScript> _assetTypeScripts = new List<MonoScript>();
        private SerializedObject _selectionObject;
        private string _detailsKey;
        // Column layout and per-asset component lists change independently. Names,
        // fields and links can change without touching a single column, so they are
        // tracked separately: columns are only rebuilt when their own key set moves.
        private string _columnSignature;
        private string _columnTypeKey;
        private Dictionary<Object, string> _contents = new Dictionary<Object, string>();
        // Unity rebuilds the whole list view synchronously for every column added,
        // removed or reordered, so cell content is skipped until the layout is final.
        private bool _suppressCellBinding;
        private bool _changingSelection;
        private bool _queued;
        private bool _rescan;
        private Type AssetType => _script != null ? _script.GetClass() : null;

        [MenuItem("Tools/Anvelop/Components/Asset Table")]
        public static void OpenWindow()
        {
            var selected = Selection.objects.OfType<ScriptableObject>().Where(asset => ComponentContainerPaths.Find(asset.GetType()).Count > 0).ToArray();
            if (selected.Length > 0) OpenFor(selected, ComponentContainerPaths.Find(selected[0].GetType())[0]);
            else GetWindow<ComponentsTableWindow>("Components Table").Show();
        }

        internal static void OpenFor(Object[] owners, string path)
        {
            if (owners == null || !(owners.FirstOrDefault() is ScriptableObject first)) return;
            var window = GetWindow<ComponentsTableWindow>("Components Table");
            window._script = MonoScript.FromScriptableObject(first);
            window._containerPath = path;
            window._query = "";
            window._selectedCells.Clear(); window._cellAnchor = null;
            window._selected = owners.Where(owner => owner != null && owner.GetType() == first.GetType()).Distinct().ToList();
            window.CreateGUI();
            window.Show();
        }

        private void OnEnable()
        {
            LoadTablePresentation();
            LoadViews();
            _simpleView = EditorPrefs.GetBool(SimpleViewPreferenceKey, true);
            _showSavedFilters = EditorPrefs.GetBool(SavedFiltersVisibilityPreferenceKey, false);
            _showConsole = EditorPrefs.GetBool(ConsolePreferenceKey, false);
            _consoleTimestamps = EditorPrefs.GetBool(ConsoleTimestampsPreferenceKey, true);
            _consoleShowOnLog = EditorPrefs.GetBool(ConsoleShowOnLogPreferenceKey, false);
            _consoleHeight = Mathf.Max(90, EditorPrefs.GetFloat(ConsoleHeightPreferenceKey, 180));
            minSize = new Vector2(800, 400);
            EditorApplication.projectChanged += ProjectChanged;
            Undo.undoRedoPerformed += ValuesChanged;
            ObjectChangeEvents.changesPublished += ObjectsChanged;
            ComponentsTableExtensions.Changed += RebuildMenuBar;
            ComponentsTableExtensions.ToolbarChanged += RebuildToolbarButtons;
            ComponentsTableThemes.Changed += TableThemeChanged;
            ComponentTableSavedFilters.Changed += RefreshSavedFilters;
            ComponentOrderSettings.Changed += ComponentOrderChanged;
        }

        private void OnDisable()
        {
            EndAssetNameEdit(false, false);
            SaveActiveView(); _viewSave?.Pause(); _viewSave = null;
            _viewTabsInteraction?.Cancel(); _viewTabsScroll = null;
            ReleaseConsoleViews();
            CancelRowDrag();
            EditorApplication.projectChanged -= ProjectChanged;
            Undo.undoRedoPerformed -= ValuesChanged;
            ObjectChangeEvents.changesPublished -= ObjectsChanged;
            ComponentsTableExtensions.Changed -= RebuildMenuBar;
            ComponentsTableExtensions.ToolbarChanged -= RebuildToolbarButtons;
            ComponentsTableThemes.Changed -= TableThemeChanged;
            ComponentTableSavedFilters.Changed -= RefreshSavedFilters;
            ComponentOrderSettings.Changed -= ComponentOrderChanged;
            _savedFiltersInteraction?.Cancel();
            CaptureCollapsedSavedFilterGroups();
            _savedFiltersList = null; _savedFiltersSplit = null;
            _menuBar = null;
            _menuTools = null;
            _extensionToolbar = null; _toolbarButtons.Clear();
            ReleaseDetails();
            ReleaseCellDraft();
            ReleaseCells();
            _simpleRows.Clear();
        }

        private void TableThemeChanged()
        {
            ComponentsTableThemes.Apply(rootVisualElement);
            rootVisualElement.schedule.Execute(() =>
            {
                QueueGroupLayout();
                foreach (var icon in rootVisualElement.Query(className: "acmp-pin-icon").ToList()) icon.MarkDirtyRepaint();
            }).ExecuteLater(30);
        }

        private void ProjectChanged() { _assetTypesDirty = true; QueueRefresh(true); }
        private void ComponentOrderChanged()
        {
            FinishViewEditing(false); _viewSave?.Pause(); ResetStructureCache(); QueueRefresh(false);
        }
        private void ValuesChanged() => QueueRefresh(false);
        private void ObjectsChanged(ref ObjectChangeEventStream stream)
        {
            for (var i = 0; i < stream.length; i++)
                if (stream.GetEventType(i) == ObjectChangeKind.ChangeAssetObjectProperties)
                { QueueRefresh(false); return; }
        }

        private void QueueRefresh(bool rescan)
        {
            _rescan |= rescan;
            if (_queued || _table == null) return;
            _queued = true;
            rootVisualElement.schedule.Execute(() =>
            {
                _queued = false;
                var scan = _rescan; _rescan = false;
                Refresh(scan);
            }).ExecuteLater(120);
        }

        public void CreateGUI()
        {
            EndAssetNameEdit(false, false);
            SaveActiveView(); _viewSave?.Pause(); _viewSave = null;
            _viewTabsInteraction?.Cancel(); _restoreViewColumns = true;
            _savedFiltersInteraction?.Cancel();
            CaptureCollapsedSavedFilterGroups();
            CancelSavedFilterEditor();
            ReleaseConsoleViews();
            _menuTools = null;
            _extensionToolbar = null; _toolbarButtons.Clear();
            CancelRowDrag();
            ReleaseDetails();
            ReleaseCellDraft();
            ReleaseCells();
            ResetStructureCache();
            _componentGroups = null;
            _queued = false;
            var root = rootVisualElement;
            root.Clear();
            root.UnregisterCallback<KeyDownEvent>(TableEscape, TrickleDown.TrickleDown);
            root.RegisterCallback<KeyDownEvent>(TableEscape, TrickleDown.TrickleDown);
            _groupLayoutQueued = false;
            ComponentsTableThemes.Apply(root);
            root.AddToClassList("acmp-table-window");
            _menuBar = new Toolbar { name = "tableMenuBar" };
            _menuBar.AddToClassList("acmp-table-menu-bar");
            root.Add(_menuBar);
            RebuildMenuBar();
            _menuTools = new VisualElement { name = "tableTypeTools" };
            _menuTools.AddToClassList("acmp-table-menu-tools");
            _menuBar.Add(_menuTools);
            var viewControls = ConfigureViewTabs(root);
            var toolbar = new VisualElement { name = "tableToolbar" };
            toolbar.AddToClassList("acmp-window-toolbar");
            toolbar.AddToClassList("acmp-table-tools");
            var search = new ToolbarSearchField
            {
                name = "assetFilter", value = _query,
                tooltip = "Filter assets by name, path or GUID (full or partial). Space-separated words must all match.\n" +
                    "Compare values with short names: cost > 20, title ~ gun, power.min >= 5. Type a few letters for suggestions.\n" +
                    "Use is:missing to show rows with missing required components."
            };
            search.AddToClassList("acmp-search"); toolbar.Add(search);
            _assetTypes = new PopupField<MonoScript>
            {
                name = "assetType",
                formatSelectedValueCallback = AssetTypeLabel, formatListItemCallback = AssetTypeLabel,
                tooltip = "Asset type · Switch between ScriptableObject types with a serialized Components field."
            };
            _assetTypes.AddToClassList("acmp-table-type");
            _menuTools.Add(_assetTypes);
            _containers = new PopupField<string>(new List<string> { _containerPath ?? "" }, 0)
            { tooltip = "Components field · Choose which container to display when the asset has several." };
            _containers.AddToClassList("acmp-table-container");
            _menuTools.Add(_containers);
            var refresh = ComponentsEditorUI.Button("Refresh", () => Refresh(true, true));
            refresh.name = "tableRefresh";
            _menuTools.Add(refresh);
            _extensionToolbar = new VisualElement { name = "tableToolbarExtensions" };
            _extensionToolbar.AddToClassList("acmp-toolbar-extensions");
            toolbar.Add(_extensionToolbar);
            RebuildToolbarButtons();
            ConfigureSimpleView(toolbar);
            viewControls.Add(toolbar);
            _assetTypes.RegisterValueChangedCallback(evt =>
            {
                SetAssetType(evt.newValue);
                ConfigureContainers();
                Refresh(true);
            });
            _containers.RegisterValueChangedCallback(evt =>
            {
                _containerPath = evt.newValue;
                _selectedCells.Clear(); _cellAnchor = null;
                ResetStructureCache();
                ReleaseDetails();
                RefreshSavedFilters();
                Refresh(false);
            });
            ConfigureFilterCompletion(search);
            _filterHint = ComponentsEditorUI.Text("", "acmp-muted"); _filterHint.name = "filterHint";
            _filterHint.AddToClassList("acmp-filter-hint");
            _filterHint.EnableInClassList("acmp-hidden", true);
            root.Add(_filterHint);
            search.RegisterValueChangedCallback(evt => { _query = evt.newValue; ApplyFilter(); RefreshCompletion(); });
            _cellEditor = new VisualElement { name = "cellEditor" };
            _cellEditor.AddToClassList("acmp-cell-editor");
            _message = new HelpBox("", HelpBoxMessageType.Info); root.Add(_message);
            var split = _split = new TwoPaneSplitView(1, 340, TwoPaneSplitViewOrientation.Horizontal);
            split.AddToClassList("acmp-table-body");
            _table = new MultiColumnListView
            {
                name = "assetTable", itemsSource = _visible, selectionType = SelectionType.Multiple,
                fixedItemHeight = 28 * TableScale, showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly
            };
            _table.columns.reorderable = false;
            _table.headerContextMenuPopulateEvent += ColumnVisibilityMenu;
            _table.AddToClassList("acmp-asset-table");

            _table.selectionChanged += selection =>
            {
                if (_changingSelection) return;
                _selected = selection.OfType<Object>().Where(asset => asset != null).ToList();
                _selectedCells.Clear(); _activeCell = null; _cellAnchor = null;
                // Picking rows makes the pane show those rows, not the last shared source.
                SelectInspectorTab(InspectorTab.Rows);
                PruneCellSelection(); UpdateSummary(); ShowDetails();
            };
            var grid = new VisualElement(); grid.AddToClassList("acmp-table-grid");
            grid.RegisterCallback<KeyDownEvent>(CellKeyDown, TrickleDown.TrickleDown);
            _componentGroups = new VisualElement { name = "componentGroups" };
            _componentGroups.AddToClassList("acmp-table-groups");
            _componentGroups.RegisterCallback<GeometryChangedEvent>(_ => QueueGroupLayout());
            grid.Add(_componentGroups);
            grid.Add(_table);
            _pinnedRows.Clear();
            _pinnedNames = new VisualElement { name = "pinnedAssetNames", pickingMode = PickingMode.Ignore };
            _pinnedNames.AddToClassList("acmp-pinned-names");
            _pinnedHeader = new VisualElement();
            _pinnedHeader.Add(CreateColumnHeader("asset", "Asset", null, "", false));
            _pinnedHeader.AddToClassList("acmp-pinned-header");
            AddPinnedResizeHandle(_pinnedHeader, "asset");
            grid.Add(_pinnedNames); grid.Add(_pinnedHeader);
            _pinGrid = grid;
            _pinnedColumns.Clear();
            var tableScroll = _table.Q<ScrollView>();
            _pinnedNames.RegisterCallback<WheelEvent>(evt =>
            {
                using (var forwarded = WheelEvent.GetPooled(evt))
                { forwarded.target = tableScroll.contentViewport; tableScroll.contentViewport.SendEvent(forwarded); }
                evt.StopPropagation();
            });
            grid.RegisterCallback<WheelEvent>(evt => ScrollTable(evt, tableScroll), TrickleDown.TrickleDown);
            tableScroll.horizontalScroller.valueChanged += _ => { UpdatePinnedNames(); QueueGroupLayout(); QueueViewSave(); };
            tableScroll.verticalScroller.valueChanged += _ => { UpdatePinnedNames(); QueueViewSave(); };
            tableScroll.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => QueueGroupLayout());
            split.Add(grid);
            var inspector = new VisualElement { name = "inspectorPane" };
            inspector.AddToClassList("acmp-inspector-pane");
            ConfigureInspectorTabs(inspector);
            _details = new ScrollView(ScrollViewMode.Vertical) { name = "selectionEditor" };
            _details.AddToClassList("acmp-table-details");
            inspector.Add(_details);
            split.Add(inspector);
            var body = new VisualElement(); body.AddToClassList("acmp-table-workspace");
            ConfigureSavedFilters(body, split);
            _inspectorToggle = ComponentsEditorUI.Button("", () => SetInspectorVisible(!_showInspector));
            _inspectorToggle.name = "showInspector";
            _inspectorToggle.AddToClassList("acmp-inspector-rail");
            body.Add(_inspectorToggle); root.Add(body);
            root.Add(_cellEditor);
            var statusBar = new VisualElement { name = "tableStatusBar" };
            statusBar.AddToClassList("acmp-table-status");
            _tableFeedback = new VisualElement { name = "tableFeedback" };
            _tableFeedback.AddToClassList("acmp-table-feedback"); statusBar.Add(_tableFeedback);
            _summary = ComponentsEditorUI.Text("", "acmp-muted"); _summary.name = "assetSummary";
            statusBar.Add(_summary);
            ConfigureCellSelection(statusBar);
            ConfigureConsole(root, statusBar);
            ConfigureTextureSizeSlider(statusBar);
            ConfigureTableZoom(statusBar);
            root.Add(statusBar);
            SetInspectorVisible(_showInspector);
            ConfigureAssetTypes();
            ConfigureContainers();
            Refresh(true);
            RestoreViewScroll(ActiveView); QueueViewSave();
        }

        private void ScrollTable(WheelEvent evt, ScrollView scroll)
        {
            if ((evt.ctrlKey || evt.commandKey) && !Mathf.Approximately(evt.delta.y, 0))
            {
                SetTableZoom(_tableZoom - (evt.delta.y > 0 ? 10 : -10));
                evt.StopPropagation(); evt.PreventDefault(); return;
            }
            var delta = evt.delta.x;
            if (evt.shiftKey && Mathf.Approximately(delta, 0)) delta = evt.delta.y;
            var horizontal = scroll.horizontalScroller;
            if (Mathf.Approximately(delta, 0) || !horizontal.enabledInHierarchy
                || horizontal.highValue <= horizontal.lowValue) return;
            var step = EditorGUIUtility.singleLineHeight;
            horizontal.value = Mathf.Clamp(horizontal.value + delta * step, horizontal.lowValue, horizontal.highValue);
            if (!evt.shiftKey && !Mathf.Approximately(evt.delta.y, 0))
            {
                var vertical = scroll.verticalScroller;
                if (vertical.enabledInHierarchy && vertical.highValue > vertical.lowValue)
                    vertical.value = Mathf.Clamp(vertical.value + evt.delta.y * step, vertical.lowValue, vertical.highValue);
            }
            evt.StopPropagation();
            evt.PreventDefault();
        }

        private string AssetTypeLabel(MonoScript script) => script != null
            ? ComponentOwnerTypes.Label(script)
            : "No compatible types";

        private void SetAssetType(MonoScript script)
        {
            _script = script;
            _containerPath = null;
            _query = "";
            _search?.SetValueWithoutNotify("");
            HideCompletion();
            _selected.Clear(); _selectedCells.Clear(); _cellAnchor = null;
            ResetStructureCache();
            ReleaseDetails();
            ReleaseCellDraft();
        }

        private void ConfigureAssetTypes()
        {
            if (_assetTypesDirty)
            {
                _assetTypesDirty = false;
                _assetTypeScripts = ComponentOwnerTypes.Scripts(false);
            }
            if (!_assetTypeScripts.Contains(_script)) SetAssetType(_assetTypeScripts.FirstOrDefault());
            _assetTypes.choices = _assetTypeScripts.Count > 0 ? _assetTypeScripts : new List<MonoScript> { null };
            _assetTypes.SetValueWithoutNotify(_script);
            _assetTypes.SetEnabled(_assetTypeScripts.Count > 0);
        }

        private void ConfigureContainers()
        {
            var paths = ComponentContainerPaths.Find(AssetType).ToList();
            _containerPath = ComponentContainerPaths.Resolve(AssetType, _containerPath) ?? paths.FirstOrDefault();
            _containers.choices = paths.Count > 0 ? paths : new List<string> { "" };
            _containers.SetValueWithoutNotify(_containerPath ?? "");
            _containers.SetEnabled(paths.Count > 1);
            _containers.EnableInClassList("acmp-hidden", paths.Count <= 1);
            RefreshSavedFilters();
        }

        internal void Refresh(bool rescan, bool sort = false)
        {
            _sortRowsRequested |= sort;
            if (_table == null) return;
            // Column surgery rebinds cells repeatedly; a re-entrant refresh would run
            // against a half-built header, so it is deferred to the next tick.
            if (_suppressCellBinding) { QueueRefresh(rescan); return; }
            if (_assetTypesDirty) { ConfigureAssetTypes(); ConfigureContainers(); rescan = true; }
            _simpleRows.Clear();
            RefreshRequirements();
            var type = AssetType;
            var valid = type != null && typeof(ScriptableObject).IsAssignableFrom(type) && !string.IsNullOrEmpty(_containerPath);
            if (rescan || !valid)
            {
                _assets.Clear();
                if (valid)
                    foreach (var guid in AssetDatabase.FindAssets("t:" + type.Name, new[] { "Assets" }))
                        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)))
                            if (asset != null && asset.GetType() == type && !_assets.Contains(asset)) _assets.Add(asset);
                _assets.Sort((a, b) =>
                {
                    var order = CompareNaturalText(a.name, b.name);
                    return order != 0 ? order : StringComparer.Ordinal.Compare(AssetDatabase.GetAssetPath(a), AssetDatabase.GetAssetPath(b));
                });
            }
            _assets.RemoveAll(asset => asset == null);
            _message.text = !valid ? "Choose a ScriptableObject script containing a Components field."
                : _assets.Count == 0 ? "No assets of this exact type were found under Assets." : "";
            _message.EnableInClassList("acmp-hidden", _message.text.Length == 0);
            var samples = new Dictionary<Type, IComponent>();
            var contents = new Dictionary<Object, string>();
            var changed = new List<Object>();
            foreach (var asset in _assets)
            {
                var missing = _requiredComponents.Count > 0 ? new HashSet<Type>(_requiredComponents) : null;
                var content = new StringBuilder();
                var row = _simpleView ? new Dictionary<Type, IComponent>() : null;
                if (row != null) _simpleRows[asset] = row;
                using (var serialized = new SerializedObject(asset))
                {
                    var container = ComponentRequirementsValidator.FindContainer(serialized, _containerPath);
                    var list = container == null ? null : ComponentEditorOperations.List(container);
                    for (var i = 0; list != null && i < list.arraySize; i++)
                    {
                        var raw = list.GetArrayElementAtIndex(i).managedReferenceValue as IComponent;
                        var componentType = Components.ComponentType(raw);
                        if (componentType != null && row != null && !row.ContainsKey(componentType)) row[componentType] = raw;
                        var value = Components.Resolve(raw);
                        if (value != null) missing?.Remove(value.GetType());
                        content.Append('|').Append(componentType?.AssemblyQualifiedName);
                        if (raw is SharedComponentReference reference)
                            content.Append("shared:").Append(reference.Source != null ? reference.Source.GetInstanceID() : 0).Append(value == null);
                        if (componentType != null && (!samples.ContainsKey(componentType) || samples[componentType] == null)) samples[componentType] = value;
                    }
                }
                contents[asset] = content.ToString();
                if (missing != null) _missingRequiredComponents[asset] = missing;
                if (!_contents.TryGetValue(asset, out var previous) || previous != contents[asset]) changed.Add(asset);
            }
            _contents = contents;
            foreach (var required in _requiredComponents)
                if (!samples.ContainsKey(required)) samples[required] = null;
            // Reading every serialized field of a component type is only needed to
            // discover columns, so it runs when the set of component types changes.
            // A type that only exists as broken links has no readable fields and gets
            // a status column, so its resolvable state belongs to the key as well.
            var typeKey = string.Join("|", samples.OrderBy(pair => pair.Key.AssemblyQualifiedName, StringComparer.Ordinal)
                .Select(pair => pair.Key.AssemblyQualifiedName + (pair.Value == null ? ":broken" : ":ok")));
            if (_columnTypeKey != typeKey || _columnSignature == null)
            {
                var specs = CollectColumnSpecs(samples);
                var signature = ColumnSignature(specs);
                _columnTypeKey = typeKey;
                if (_columnSignature != signature)
                {
                    _columnSignature = signature;
                    _changingSelection = true;
                    ApplyColumns(specs);
                    ApplyFilter(true);
                    return;
                }
            }
            // Column structure is intact: only rows whose component list changed need
            // their cells rebuilt, everything else keeps its bound fields.
            foreach (var cell in _cells.ToArray())
                if (!cell.Bound) continue;
                else if (changed.Contains(cell.Target.Owner)) cell.Rebuild();
                else cell.Sync();
            foreach (var pair in _pinnedRows)
                if (pair.Key.userData is Object asset && asset != null)
                {
                    pair.Key.text = asset.name; pair.Key.tooltip = AssetDatabase.GetAssetPath(asset);
                    pair.Value.text = pair.Key.text; pair.Value.tooltip = pair.Key.tooltip;
                }
            ApplyFilter(false);
        }

        private void ResetStructureCache()
        {
            _columnSignature = null;
            _columnTypeKey = null;
            _contents.Clear();
            _simpleRows.Clear();
        }

        private sealed class ColumnSpec
        {
            internal readonly Type ComponentType;
            internal readonly string Path;
            internal readonly string Title;
            internal readonly bool Complex;
            internal readonly bool ImageValue;
            internal ColumnSpec(Type componentType, string path, string title, bool complex)
            {
                ComponentType = componentType; Path = path; Title = title;
                ImageValue = path.Length > 0 && new SimpleField(componentType, path).ImageValue;
                Complex = complex && !ImageValue;
            }
            internal string Key => ComponentType.FullName + ":" + Path;
        }

        private static string ColumnSignature(List<ColumnSpec> specs)
        {
            var signature = new StringBuilder(1024);
            foreach (var spec in specs)
                signature.Append(spec.Key).Append(spec.Complex ? '!' : '.').Append(spec.Title).Append('\n');
            return signature.ToString();
        }

        private List<ColumnSpec> CollectColumnSpecs(Dictionary<Type, IComponent> samples)
        {
            var specs = new List<ColumnSpec>();
            var buffer = CreateInstance<ComponentEditBuffer>();
            buffer.hideFlags = ComponentEditBuffer.BufferFlags;
            try
            {
                var ordered = samples.Select(pair =>
                    {
                        var sample = pair.Value;
                        if (sample == null)
                            try { sample = (IComponent)Activator.CreateInstance(pair.Key); }
                            catch (Exception) { /* Keep broken references visible even if the component cannot be constructed. */ }
                        return (type: pair.Key, value: pair.Value, orderSample: sample);
                    })
                    .OrderBy(pair => pair.orderSample, Comparer<IComponent>.Create(ComponentOrderSettings.instance.Compare))
                    .ThenBy(pair => pair.type.FullName, StringComparer.Ordinal);
                foreach (var item in ordered)
                {
                    var pair = new KeyValuePair<Type, IComponent>(item.type, item.value);
                    if (pair.Value == null) { specs.Add(new ColumnSpec(pair.Key, "", "Status", true)); continue; }
                    buffer.value = pair.Value;
                    using (var serialized = new SerializedObject(buffer))
                    {
                        var root = serialized.FindProperty("value");
                        var cursor = root.Copy();
                        var end = root.GetEndProperty();
                        var enter = true;
                        var count = 0;
                        while (cursor.NextVisible(enter) && !SerializedProperty.EqualContents(cursor, end))
                        {
                            enter = cursor.propertyType == SerializedPropertyType.Generic && !cursor.isArray && cursor.hasVisibleChildren;
                            if (enter) continue;
                            var relative = cursor.propertyPath.Substring("value.".Length);
                            var complex = cursor.isArray && cursor.propertyType != SerializedPropertyType.String
                                || cursor.propertyType == SerializedPropertyType.ManagedReference || cursor.propertyType == SerializedPropertyType.Generic
                                || cursor.propertyType == SerializedPropertyType.Bounds || cursor.propertyType == SerializedPropertyType.BoundsInt
                                || cursor.propertyType == SerializedPropertyType.Rect || cursor.propertyType == SerializedPropertyType.RectInt
                                || RequiresExpandedColumnEditor(cursor, pair.Key, relative);
                            specs.Add(new ColumnSpec(pair.Key, relative, ObjectNames.NicifyVariableName(relative.Replace('.', ' ')), complex));
                            count++;
                        }
                        if (count == 0) specs.Add(new ColumnSpec(pair.Key, "", "", true));
                    }
                }
            }
            finally { buffer.value = null; DestroyImmediate(buffer); }
            return specs;
        }

        private static bool RequiresExpandedColumnEditor(SerializedProperty property, Type type, string path)
        {
            if (property.propertyType == SerializedPropertyType.String && new SimpleField(type, path).MultilineValue) return true;
            try { return EditorGUI.GetPropertyHeight(property, GUIContent.none, true) > 26; }
            // Custom drawers may also depend on an IMGUI view. Column discovery runs
            // from UI Toolkit callbacks; defer these fields to the expanded editor.
            catch (ArgumentException) when (Event.current == null) { return true; }
        }

        private void ApplyColumns(List<ColumnSpec> specs)
        {
            var preferences = _table.columns.ToDictionary(column => column.name, column => (column.width, column.visible));
            ReleaseCells();
            _suppressCellBinding = true;
            try
            {
                ClearPinnedColumnViews();
                _table.columns.Clear();
                _columnFields.Clear();
                _textureColumns.Clear();
                _groupLabels.Clear();
                _groupSegments.Clear();
                _componentGroups.Clear();
                _table.columns.Add(new Column
                {
                    name = "asset", title = "Asset", width = 180 * TableScale, minWidth = 120 * TableScale,
                    makeHeader = () => CreateColumnHeader("asset", "Asset", null, "", false),
                    makeCell = MakeAssetName,
                    bindCell = (element, index) =>
                    {
                        if (_suppressCellBinding) return;
                        if (_renamingAsset != null && _renamingAsset != _visible[index]) CancelAssetNameEdit((Label)element);
                        ((Label)element).text = _visible[index].name;
                        element.EnableInClassList("acmp-table-row-alternate", index % 2 != 0);
                        element.tooltip = AssetDatabase.GetAssetPath(_visible[index]);
                        element.userData = _visible[index];
                        QueueGroupLayout();
                    },
                    unbindCell = (element, _) => CancelAssetNameEdit((Label)element),
                    destroyCell = element =>
                    {
                        CancelAssetNameEdit((Label)element);
                        if (_pinnedRows.TryGetValue((Label)element, out var pinned)) pinned.RemoveFromHierarchy();
                        _pinnedRows.Remove((Label)element);
                    }
                });
                foreach (var spec in specs)
                {
                    if (!_groupLabels.ContainsKey(spec.ComponentType))
                    {
                        var group = new Label(ObjectNames.NicifyVariableName(spec.ComponentType.Name))
                        { name = "group:" + spec.ComponentType.FullName, tooltip = spec.ComponentType.FullName };
                        group.AddToClassList("acmp-table-group");
                        group.EnableInClassList("acmp-table-group-alternate", _groupLabels.Count % 2 != 0);
                        _groupLabels.Add(spec.ComponentType, group);
                        _componentGroups.Add(group);
                    }
                    AddFieldColumn(spec);
                }
                foreach (var column in _table.columns)
                    if (preferences.TryGetValue(column.name, out var preference))
                    { column.width = preference.width; column.visible = preference.visible; }
                RestoreViewColumns();
                OrderPinnedColumns();
                ApplyTablePresentation();
                QueueGroupLayout();
            }
            finally { _suppressCellBinding = false; }
        }

        private VisualElement MakeAssetName()
        {
            var label = new Label(); label.AddToClassList("acmp-table-asset-name");
            StyleAssetName(label);
            var pinned = new Label(); pinned.AddToClassList("acmp-pinned-name");
            StyleAssetName(pinned);
            _pinnedRows.Add(label, pinned); _pinnedNames.Add(pinned);
            label.AddManipulator(new ContextualMenuManipulator(evt => BuildAssetMenu(evt.menu, label.userData as Object)));
            pinned.AddManipulator(new ContextualMenuManipulator(evt => BuildAssetMenu(evt.menu, label.userData as Object)));
            label.RegisterCallback<GeometryChangedEvent>(_ => UpdatePinnedNames());
            label.RegisterCallback<PointerDownEvent>(evt => AssetNamePointerDown(evt, label));
            pinned.RegisterCallback<PointerDownEvent>(evt =>
            {
                using (var forwarded = PointerDownEvent.GetPooled(evt))
                { forwarded.target = label; label.SendEvent(forwarded); }
                evt.StopPropagation();
            });
            pinned.RegisterCallback<PointerUpEvent>(evt =>
            {
                using (var forwarded = PointerUpEvent.GetPooled(evt))
                { forwarded.target = label; label.SendEvent(forwarded); }
                evt.StopPropagation();
            });
            return label;
        }

        private void AssetNamePointerDown(PointerDownEvent evt, Label label)
        {
            if (evt.target is VisualElement target && _assetRenameInput != null && (target == _assetRenameInput || _assetRenameInput.Contains(target))) return;
            if (evt.button != 0 || !(label.userData is Object asset)) return;
            SelectInspectorTab(InspectorTab.Rows);
            if (evt.clickCount != 2) { BeginRowDrag(evt, asset); return; }
            EndAssetNameEdit(true, false);
            CancelRowDrag();
            SetSelection(new[] { asset });
            EditDetails(asset, null);
            _cellPointerCaptured = true;
            evt.StopImmediatePropagation(); evt.PreventDefault();
        }

        private void UpdatePinnedNames()
        {
            if (_pinnedNames == null || _table == null) return;
            var scroll = _table.Q<ScrollView>();
            var column = _table.columns.FirstOrDefault(item => item.name == "asset");
            var show = _pinAssetNames && column != null && column.visible;
            _pinnedNames.EnableInClassList("acmp-hidden", !show);
            _pinnedHeader.EnableInClassList("acmp-hidden", !show);
            if (!show) { UpdatePinnedColumns(); return; }
            var viewport = scroll.contentViewport.worldBound;
            var origin = _pinnedNames.parent.WorldToLocal(viewport.position);
            var nativeHeader = _table.Query<VisualElement>(className: "unity-multi-column-header__column").ToList()
                .FirstOrDefault(header => header.name == "asset");
            var width = Mathf.Min(nativeHeader?.layout.width ?? column.width.value, viewport.width);
            _pinnedNames.style.left = origin.x; _pinnedNames.style.top = origin.y;
            _pinnedNames.style.width = width; _pinnedNames.style.height = viewport.height;
            _pinnedHeader.style.left = origin.x; _pinnedHeader.style.top = 0;
            _pinnedHeader.style.width = width; _pinnedHeader.style.height = origin.y;
            AlignPinnedHeader(_pinnedHeader, nativeHeader);
            foreach (var pair in _pinnedRows)
            {
                var asset = pair.Key.userData as Object;
                var visible = pair.Key.panel != null && asset != null && _visible.Contains(asset)
                    && pair.Key.worldBound.yMax > viewport.yMin && pair.Key.worldBound.yMin < viewport.yMax;
                pair.Value.EnableInClassList("acmp-hidden", !visible);
                if (!visible) continue;
                pair.Value.text = pair.Key.text; pair.Value.tooltip = pair.Key.tooltip;
                pair.Value.style.left = pair.Key.layout.x;
                pair.Value.style.width = pair.Key.worldBound.width; pair.Value.style.right = StyleKeyword.Auto;
                pair.Value.style.top = pair.Key.worldBound.yMin - viewport.yMin;
                pair.Value.style.height = pair.Key.worldBound.height;
                pair.Value.style.paddingLeft = pair.Key.resolvedStyle.paddingLeft;
                pair.Value.EnableInClassList("acmp-pinned-name-selected", _selected.Contains(asset));
                pair.Value.EnableInClassList("acmp-table-row-alternate", _visible.IndexOf(asset) % 2 != 0);
            }
            UpdatePinnedColumns();
        }

        private void QueueGroupLayout()
        {
            if (_groupLayoutQueued || _componentGroups == null) return;
            _groupLayoutQueued = true;
            _componentGroups.schedule.Execute(() =>
            {
                _groupLayoutQueued = false;
                LayoutComponentGroups();
            });
        }

        private void LayoutComponentGroups()
        {
            UpdateTableRowHeight();
            UpdatePinnedNames();
            var headers = _table.Query<VisualElement>(className: "unity-multi-column-header__column").ToList();
            var viewport = _table.Q<ScrollView>().contentViewport;
            _componentGroups.style.width = viewport.layout.width;
            var clipLeft = PinnedWidth();
            foreach (var label in _groupLabels.Values) label.AddToClassList("acmp-hidden");
            foreach (var label in _groupSegments) label.AddToClassList("acmp-hidden");
            Type currentType = null;
            Label currentLabel = null;
            var segmentIndex = 0;
            foreach (var header in headers.Where(header => header.resolvedStyle.display != DisplayStyle.None && header.layout.width > 0)
                .OrderBy(header => header.worldBound.xMin))
            {
                if (!_columnFields.TryGetValue(header.name, out var field)) { currentType = null; continue; }
                StyleComponentColumn(header, header.name, field.ComponentType);
                var left = header.worldBound.xMin - _componentGroups.worldBound.xMin;
                var right = header.worldBound.xMax - _componentGroups.worldBound.xMin;
                if (right <= clipLeft || left >= viewport.layout.width) continue;
                if (field.ComponentType != currentType)
                {
                    currentType = field.ComponentType;
                    if (segmentIndex == _groupSegments.Count)
                    {
                        var label = new Label(); label.AddToClassList("acmp-table-group");
                        label.style.fontSize = 12 * TableScale;
                        _groupSegments.Add(label); _componentGroups.Add(label);
                    }
                    currentLabel = _groupSegments[segmentIndex++];
                    currentLabel.text = ObjectNames.NicifyVariableName(currentType.Name);
                    currentLabel.tooltip = currentType.FullName;
                    currentLabel.RemoveFromClassList("acmp-hidden");
                    currentLabel.EnableInClassList("acmp-table-group-alternate", _groupLabels[currentType].ClassListContains("acmp-table-group-alternate"));
                    currentLabel.style.left = Mathf.Max(clipLeft, left);
                }
                currentLabel.style.width = Mathf.Max(0, Mathf.Min(right, viewport.layout.width) - currentLabel.style.left.value.value);
            }
            foreach (var cell in _cells)
                cell.UpdateGroupStyle();
        }

        private void StyleComponentColumn(VisualElement element, string key, Type type)
        {
            var first = _table.columns.FirstOrDefault(column => column.visible
                && _columnFields.TryGetValue(column.name, out var field) && field.ComponentType == type);
            element.EnableInClassList("acmp-table-group-start", first?.name == key);
            element.EnableInClassList("acmp-table-group-alternate", _groupLabels.TryGetValue(type, out var group)
                && group.ClassListContains("acmp-table-group-alternate"));
        }

        private void AddFieldColumn(ColumnSpec spec)
        {
            var key = spec.Key;
            var type = spec.ComponentType;
            var relativePath = spec.Path;
            var title = spec.Title;
            var complex = spec.Complex;
            if (spec.ImageValue) _textureColumns.Add(key);
            _columnFields[key] = new ComponentTableCell(null, type, relativePath);
            _table.columns.Add(new Column
            {
                makeHeader = () => CreateColumnHeader(key, title.Length > 0 ? title : "Status", type, relativePath, complex),
                name = key, title = ObjectNames.NicifyVariableName(type.Name) + (title.Length > 0 ? " · " + title : ""),
                width = 210 * TableScale, minWidth = 100 * TableScale,
                makeCell = () => { var cell = new VisualElement(); cell.AddToClassList("acmp-table-cell"); return cell; },
                bindCell = (cell, index) =>
                {
                    UnbindCell(cell);
                    if (_suppressCellBinding) return;
                    StyleComponentColumn(cell, key, type);
                    cell.EnableInClassList("acmp-table-row-alternate", index % 2 != 0);
                    if (cell.userData is CellBinding binding) binding.Rebind(_visible[index]);
                    else
                    {
                        binding = new CellBinding(this, cell, _visible[index], type, relativePath, complex);
                        cell.userData = binding; _cells.Add(binding);
                    }
                    AddPinnedCell(cell, type, relativePath, complex, _visible[index]);
                },
                unbindCell = (cell, _) => UnbindCell(cell), destroyCell = DestroyCell
            });
        }

        private void GroupColumnGeometryChanged(GeometryChangedEvent evt) { QueueGroupLayout(); QueueViewSave(); }

        private void UnbindCell(VisualElement cell)
        {
            RemovePinnedCell(cell);
            if (cell.userData is CellBinding binding) binding.Unbind();
        }

        private void DestroyCell(VisualElement cell)
        {
            RemovePinnedCell(cell);
            if (cell.userData is CellBinding binding) { _cells.Remove(binding); binding.Dispose(); }
            cell.userData = null;
        }

        private void ReleaseCells()
        {
            ClearPinnedColumnViews();
            foreach (var cell in _cells.ToArray()) cell.Dispose();
            _cells.Clear();
        }

        private void ApplyFilter(bool rebuild = false)
        {
            var filter = ComponentTableFilter.Compile(_query, _containerPath, _columnFields.Values, HasMissingRequiredComponents);
            UpdateRowOrder();
            var filtered = _rowOrder.Where(asset => filter.Matches(asset, AssetDatabase.GetAssetPath(asset))).ToList();
            if (_filterHint != null)
            {
                _filterHint.text = filter.MissingRequiredOnly && _requiredComponents.Count == 0
                    ? "No required components are configured for this asset type and Components field." : filter.Problems;
                _filterHint.EnableInClassList("acmp-hidden", _filterHint.text.Length == 0);
            }
            var changed = !_visible.SequenceEqual(filtered);
            _changingSelection = true;
            if (changed || rebuild)
            {
                EndAssetNameEdit(false, false);
                CancelRowDrag();
                if (_cells.Any(cell => cell.Editing))
                {
                    foreach (var cell in _cells.Where(cell => cell.Editing).ToArray()) cell.EndEdit();
                    _table.Focus();
                }
                _visible.Clear(); _visible.AddRange(filtered);
                _table.Rebuild();
            }
            _selected.RemoveAll(asset => asset == null || !_visible.Contains(asset));
            var indices = _selected.Select(asset => _visible.IndexOf(asset)).OrderBy(index => index).ToArray();
            // Reapplying an unchanged selection returns keyboard focus to the list itself.
            if (changed || rebuild || !indices.SequenceEqual(_table.selectedIndices.OrderBy(index => index)))
                _table.SetSelectionWithoutNotify(indices);
            _changingSelection = false;
            PruneCellSelection();
            UpdateSummary(); ShowDetails(); UpdateSortButtons(); UpdateSavedFilterSelection();
            QueueViewSave();
        }

        private void SetSelection(IEnumerable<Object> assets, bool preserveCells = false)
        {
            if (!preserveCells)
            {
                _selectedCells.Clear(); _activeCell = null; _cellAnchor = null;
                PruneCellSelection();
            }
            _selected = assets.Where(asset => asset != null && _visible.Contains(asset)).Distinct().ToList();
            _table.SetSelectionWithoutNotify(_selected.Select(asset => _visible.IndexOf(asset)));
            // Selecting rows targets the row inspector rather than a shared source.
            SelectInspectorTab(InspectorTab.Rows);
            _table.Focus();
            UpdateSummary(); ShowDetails();
        }

        private void UpdateSummary()
        {
            _summary.text = $"{_visible.Count} / {_assets.Count} assets · {_selected.Count} {(_selected.Count == 1 ? "asset" : "assets")} selected";
            UpdatePinnedNames();
        }

        private void ReleaseDetails()
        {
            _detailsKey = null;
            _details?.Unbind(); _details?.Clear();
            _selectionObject?.Dispose(); _selectionObject = null;

        }

        private void ShowDetails()
        {
            UpdateToolbarButtons();
            ShowCellEditor();
            if (_details == null || !_showInspector) return;
            // A deleted source falls back to the selected rows instead of an empty pane.
            if (_inspectorTab == InspectorTab.Shared && _sharedSource == null) _inspectorTab = InspectorTab.Rows;
            UpdateInspectorTabs();
            var key = DetailsKey();
            if (_detailsKey == key) return;
            ReleaseDetails(); _detailsKey = key;
            if (_inspectorTab == InspectorTab.Shared && _sharedSource != null)
            {
                ShowSharedDetails();
                return;
            }
            _details.Add(ComponentsEditorUI.Text(_selected.Count == 0 ? "Select rows to edit together" : $"Edit selection · {_selected.Count} assets", "acmp-section-title"));
            if (_selected.Count == 0) return;
            _selectionObject = new SerializedObject(_selected.ToArray());
            var property = ComponentRequirementsValidator.FindContainer(_selectionObject, _containerPath);
            if (property == null) return;
            property.isExpanded = true;
            // This pane lives in the table, so it never offers to open the table and it
            // shows shared sources itself instead of selecting them in Unity.
            _details.Add(ComponentsMultiEditor.CreateGUI(property, null, false, (source, type) => ShowSharedSource(source, type)));
            RevealDetailsComponent(_inspectorReveal);
        }

        private void EditDetails(Object asset, Type type)
        {
            if (!_selected.Contains(asset)) SetSelection(new[] { asset });
            SelectInspectorTab(InspectorTab.Rows);
            _inspectorReveal = type;
            SetInspectorVisible(true);
            ShowDetails();
            RevealDetailsComponent(type);
        }

        private sealed class CellBinding : IDisposable
        {
            private readonly VisualElement cell;
            private readonly bool complex;
            private ComponentMultiEditSession session;
            private VisualElement field;
            private Button sharedSourceButton;
            private VisualElement preview;
            private readonly SimpleField simpleField;
            private ContextualMenuManipulator contextMenu;
            private enum ContentState { Missing, Broken, Complex, Shared, Local }
            private ContentState contentKind;
            internal bool Editing;
            internal bool Bound { get; private set; } = true;
            /// <summary>True for a cell that renders a shared value, which cannot be edited.</summary>
            internal bool Shared => contentKind == ContentState.Shared;
            internal bool VisiblePinned => cell.ClassListContains("acmp-pinned-cell")
                && cell.parent != null && !cell.parent.ClassListContains("acmp-hidden");
            private readonly ComponentsTableWindow window;
            internal ComponentTableCell Target { get; private set; }
            internal bool Selectable;
            internal CellBinding(ComponentsTableWindow window, VisualElement cell, Object asset, Type type, string path, bool complex)
            {
                this.cell = cell;
                this.complex = complex;
                this.window = window;
                Target = new ComponentTableCell(asset, type, path);
                if (!complex) simpleField = new SimpleField(type, path);
                contextMenu = new ContextualMenuManipulator(evt => window.BuildCellMenu(evt.menu, Target));
                cell.AddManipulator(contextMenu);
                cell.name = "cell:" + asset.GetInstanceID() + ":" + type.FullName + ":" + path;
                BuildContent();
                UpdatePresentation();
            }

            internal void Unbind()
            {
                if (window._simpleView && field != null) EndEdit();
                Bound = false;
                Editing = false;
            }

            internal void Rebind(Object asset)
            {
                var previous = Target.Owner;
                // Selection stores these addresses too; never mutate a selected address
                // when Unity recycles its visual for a different row.
                Target = new ComponentTableCell(asset, Target.ComponentType, Target.Path);
                Bound = true;
                cell.name = "cell:" + asset.GetInstanceID() + ":" + Target.ComponentType.FullName + ":" + Target.Path;
                var raw = RawComponent();
                if (ContentKind(raw) != contentKind)
                { Rebuild(); return; }
                UpdateTooltip(raw);
                if (window._simpleView) UpdatePreview();
                else if (previous != asset) session?.Rebind(asset);
                else session?.Sync();
                UpdateTextureInput();
                UpdateSelection();
            }

            private IComponent RawComponent()
            {
                if (window._simpleView) return window.SimpleComponent(Target.Owner, Target.ComponentType);
                using (var serialized = new SerializedObject(Target.Owner))
                {
                    var container = ComponentRequirementsValidator.FindContainer(serialized, window._containerPath);
                    return (container == null ? null : ComponentEditorOperations.Find(container, Target.ComponentType))?.managedReferenceValue as IComponent;
                }
            }

            private ContentState ContentKind(IComponent raw) => raw == null ? ContentState.Missing
                : Components.Resolve(raw) == null ? ContentState.Broken
                : raw is SharedComponentReference ? ContentState.Shared : complex ? ContentState.Complex : ContentState.Local;

            private void UpdateTooltip(IComponent raw)
            {
                cell.tooltip = contentKind == ContentState.Missing || contentKind == ContentState.Broken
                    ? "Component missing. Use the selection editor to add or repair it."
                    : raw is SharedComponentReference reference
                        ? $"Shared · Read only · {reference.Source.name}\nDouble-click to open the source in the Inspector pane."
                        : $"{Target.Owner.name} · {Target.ComponentType.Name} · {Target.Path}";
                if (sharedSourceButton != null)
                    sharedSourceButton.tooltip = cell.tooltip + "\nClick S to choose a different shared source.";
            }

            // Recreates the content of this cell on its existing element. A component
            // appearing, disappearing or changing its link only affects its own row,
            // so the rest of the grid keeps its bound fields.
            internal void Rebuild()
            {
                ReleaseContent();
                BuildContent();
                UpdatePresentation();
            }

            private void ReleaseContent()
            {
                cell.Unbind(); cell.Clear();
                session?.Dispose(); session = null;
                field = null; sharedSourceButton = null; preview = null; Editing = false; Selectable = false;
                cell.RemoveFromClassList("acmp-table-cell-selected");
                cell.RemoveFromClassList("acmp-table-cell-shared");
                cell.RemoveFromClassList("acmp-table-required-missing");
            }

            private void BuildContent()
            {
                var asset = Target.Owner;
                var type = Target.ComponentType;
                var path = Target.Path;
                if (asset == null || type == null) return;
                var raw = RawComponent();
                contentKind = ContentKind(raw);
                UpdateTooltip(raw);
                if (raw == null || Components.Resolve(raw) == null)
                {
                    var add = ComponentsEditorUI.Button(raw is SharedComponentReference ? "Broken reference…" : "＋ Add component", () =>
                    {
                        if (raw is SharedComponentReference) window.EditDetails(Target.Owner, type);
                        else { ComponentEditorOperations.Add(new[] { Target.Owner }, window._containerPath, type); window.QueueRefresh(false); }
                    });
                    add.name = "missingComponentAction";
                    cell.Add(add);
                    UpdateRequirementStyle();
                    return;
                }
                if (complex || (window._simpleView && !simpleField.Supported))
                {
                    cell.Add(ComponentsEditorUI.Button(path.Length == 0 ? "Present" : "Edit…", () => window.EditDetails(Target.Owner, type)));
                    AddSharedSourceButton();
                    return;
                }
                if (window._simpleView)
                {
                    preview = simpleField.ImageValue && window._textureSize > 0 ? (VisualElement)new Image { scaleMode = ScaleMode.ScaleToFit }
                        : simpleField.ColorValue ? (VisualElement)new SimpleColorPreview() : new Label();
                    preview.name = "cellPreview"; preview.pickingMode = PickingMode.Ignore;
                    if (preview is Label) preview.AddToClassList("acmp-table-preview");
                    cell.Add(preview);
                    UpdatePreview();
                    AddSharedSourceButton();
                    UpdateSelection();
                    return;
                }
                session = new ComponentMultiEditSession(new[] { asset }, window._containerPath, type);
                var property = session.Property.FindPropertyRelative(path);
                if (property == null) { cell.Add(ComponentsEditorUI.Text("—", "acmp-muted")); return; }
                Selectable = ComponentTableCells.Supported(property);
                CreateInput(); UpdateSelection();
                AddSharedSourceButton();
            }

            private void AddSharedSourceButton()
            {
                if (Shared)
                {
                    cell.AddToClassList("acmp-table-cell-shared");
                    var choose = ComponentsEditorUI.Button("S", () => window.ChooseSharedSource(Target));
                    sharedSourceButton = choose;
                    choose.name = "sharedSourcePicker";
                    choose.tooltip = cell.tooltip + "\nClick S to choose a different shared source.";
                    choose.SetEnabled(ComponentRequirementsValidator.CanEdit(Target.Owner));
                    choose.AddToClassList("acmp-table-shared-source"); cell.Add(choose);
                }
            }

            private void UpdatePreview()
            {
                if (preview == null) return;
                object value = null;
                var raw = RawComponent();
                Selectable = simpleField.Supported && simpleField.Read(Components.Resolve(raw), out value);
                if (preview is Image image)
                    SetTexturePreview(image, value as Object);
                else if (preview is SimpleColorPreview swatch)
                {
                    var color = value is Color rgba ? rgba : value is Color32 bytes ? (Color)bytes : Color.clear;
                    swatch.SetColor(color);
                    swatch.tooltip = Selectable ? color.ToString("G4") : "—";
                    UpdateTooltip(raw);
                    cell.tooltip += "\n" + swatch.tooltip;
                }
                else ((Label)preview).text = Selectable ? SimpleValue(value, simpleField.ObjectReference) : "—";
            }
            private void CreateInput()
            {
                if (field != null) return;
                var property = session.Property.FindPropertyRelative(Target.Path);
                if (simpleField.ImageValue)
                {
                    field = new VisualElement { name = "texturePicker" };
                    if (window._textureSize > 0)
                        field.Add(new Image { name = "texturePreview", scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore });
                    var picker = new ObjectField { name = "textureObjectField", objectType = simpleField.ValueType, allowSceneObjects = false };
                    field.Add(picker); cell.Add(field);
                    picker.RegisterValueChangedCallback(evt =>
                    {
                        if (!Bound || session == null || session.IsReadOnly || !ComponentRequirementsValidator.CanEdit(Target.Owner)) return;
                        var target = session.Property.FindPropertyRelative(Target.Path);
                        target.objectReferenceValue = evt.newValue; session.Commit(target.propertyPath);
                        UpdateTextureInput(); window._simpleRows.Remove(Target.Owner); window.QueueRefresh(false);
                    });
                    field.RegisterCallback<KeyUpEvent>(evt =>
                    {
                        if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.Escape)
                            field.schedule.Execute(() => { EndEdit(); window._table.Focus(); });
                    }, TrickleDown.TrickleDown);
                    UpdateTextureInput(); UpdatePresentation(); return;
                }
                // Unity 2022's PropertyField expands Vector4 into a generic foldout,
                // which cannot fit a fixed-height row. Use its single-line field instead.
                if (property.propertyType == SerializedPropertyType.Vector4)
                {
                    var vector = new Vector4Field();
                    field = vector; cell.Add(field); vector.BindProperty(property);
                    vector.RegisterValueChangedCallback(evt =>
                    {
                        if (!Bound || session == null || session.IsReadOnly || !ComponentRequirementsValidator.CanEdit(Target.Owner)) return;
                        var target = session.Property.FindPropertyRelative(Target.Path);
                        target.vector4Value = evt.newValue;
                        session.Commit(target.propertyPath);
                        window._simpleRows.Remove(Target.Owner); window.QueueRefresh(false);
                    });
                }
                else
                {
                    field = new PropertyField(property, ""); cell.Add(field); field.Bind(session.Serialized);
                }
                _inputPresentationZoom = -1;
                field.RegisterCallback<GeometryChangedEvent>(_ =>
                {
                    if (field == null || _inputPresentationZoom == window._tableZoom && _inputPresentationAlignment == window._cellAlignment
                        || field.Q(className: "unity-base-field") == null) return;
                    UpdatePresentation(); _inputPresentationZoom = window._tableZoom; _inputPresentationAlignment = window._cellAlignment;
                });
                field.RegisterCallback<KeyUpEvent>(evt =>
                {
                    if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.Escape)
                        field.schedule.Execute(() => { EndEdit(); window._table.Focus(); });
                });
                field.RegisterCallback<SerializedPropertyChangeEvent>(evt =>
                {
                    if (!Bound || session == null || field.panel == null) return;
                    session.Commit(evt.changedProperty.propertyPath);
                    window._simpleRows.Remove(Target.Owner);
                    window.QueueRefresh(false);
                });
            }
            private static void SetTexturePreview(Image image, Object value)
            {
                if (value is Sprite sprite && sprite != null) image.sprite = sprite;
                else
                {
                    image.sprite = null;
                    image.image = value is Texture2D || value is RenderTexture ? value as Texture
                        : value != null ? AssetPreview.GetMiniThumbnail(value) : null;
                }
                image.tooltip = SimpleValue(value, true);
            }
            private void UpdateTextureInput()
            {
                if (field == null || session == null || !simpleField.ImageValue) return;
                var value = session.Property.FindPropertyRelative(Target.Path)?.objectReferenceValue;
                field.Q<ObjectField>("textureObjectField")?.SetValueWithoutNotify(value);
                var image = field.Q<Image>("texturePreview");
                if (image != null) SetTexturePreview(image, value);
            }
            private int _inputPresentationZoom = -1;
            private CellAlignment _inputPresentationAlignment;
            internal void UpdatePresentation() => window.StyleTableCell(cell, simpleField?.Alignable == true);
            internal void UpdateGroupStyle() { if (Bound) window.StyleComponentColumn(cell, Target.ColumnKey, Target.ComponentType); }
            internal void Sync()
            {
                UpdateRequirementStyle();
                if (window._simpleView && !Editing) UpdatePreview();
                else session?.Sync();
                UpdateTextureInput();
            }
            internal void EndEdit()
            {
                Editing = false;
                if (window._simpleView && field != null)
                {
                    field.Unbind(); field.RemoveFromHierarchy(); field = null;
                    session?.Dispose(); session = null;
                    preview?.RemoveFromClassList("acmp-hidden");
                    UpdatePreview();
                }
                UpdateSelection();
            }
            internal void BeginEdit()
            {
                if (!Bound || !Selectable || Shared || !ComponentRequirementsValidator.CanEdit(Target.Owner)) return;
                if (session == null) session = new ComponentMultiEditSession(new[] { Target.Owner }, window._containerPath, Target.ComponentType);
                preview?.AddToClassList("acmp-hidden");
                CreateInput();
                Editing = true; UpdateSelection();
                var focused = false;
                field.schedule.Execute(() =>
                {
                    var text = field.Q("unity-text-input")?.Q<TextElement>();
                    var input = (VisualElement)text ?? field.Q<VisualElement>(className: "unity-object-field__object")
                        ?? field.Q<VisualElement>(className: "unity-base-field") ?? field;
                    if (input == null || input.worldBound.width <= 0) return;
                    input.Focus();
                    field.Q<IntegerField>()?.SelectAll(); field.Q<FloatField>()?.SelectAll(); field.Q<TextField>()?.SelectAll();
                    focused = true;
                }).Every(1).Until(() => focused || !Editing);
            }
            internal void UpdateSelection()
            {
                if (!Bound) return;
                UpdateRequirementStyle();
                cell.EnableInClassList("acmp-table-cell-selected", window._selectedCells.Any(target => target.Key == Target.Key));
                if (field != null)
                {
                    field.SetEnabled(!session.IsReadOnly && ComponentRequirementsValidator.CanEdit(Target.Owner));
                }
                cell.Q<Button>("sharedSourcePicker")?.SetEnabled(ComponentRequirementsValidator.CanEdit(Target.Owner));
            }

            private void UpdateRequirementStyle()
            {
                var missing = window.IsMissingRequiredComponent(Target.Owner, Target.ComponentType);
                cell.EnableInClassList("acmp-table-required-missing", missing);
                var action = cell.Q<Button>("missingComponentAction");
                if (action == null) return;
                var broken = contentKind == ContentState.Broken;
                action.text = missing ? (broken ? "Repair required…" : "＋ Add required") : (broken ? "Broken reference…" : "＋ Add component");
                action.SetEnabled(ComponentRequirementsValidator.CanEdit(Target.Owner) && (broken || ComponentEditorOperations.Types.Contains(Target.ComponentType)));
                cell.tooltip = missing ? "Required component is missing: " + ObjectNames.NicifyVariableName(Target.ComponentType.Name)
                    + (broken ? ". Repair the shared reference in the Inspector." : ". Add it to satisfy the matching requirements profiles.")
                    : "Component missing. Use the selection editor to add or repair it.";
            }
            public void Dispose()
            {
                Bound = false;
                if (ReferenceEquals(cell.userData, this)) cell.userData = null;
                if (contextMenu != null) { cell.RemoveManipulator(contextMenu); contextMenu = null; }
                ReleaseContent();
            }
        }
    }
}
