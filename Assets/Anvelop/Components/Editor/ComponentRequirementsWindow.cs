using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    public sealed class ComponentRequirementsWindow : EditorWindow
    {
        [SerializeField] private ComponentRequirementsProfile _profile;
        [SerializeField] private UnityEngine.Object _selectedAsset;
        [SerializeField] private bool _showConfiguration = true;
        private List<ComponentRequirementsValidator.Result> _results = new List<ComponentRequirementsValidator.Result>();
        private readonly List<ComponentRequirementsValidator.Result> _visible = new List<ComponentRequirementsValidator.Result>();
        private ListView _list;
        private ScrollView _details;
        private VisualElement _configuration;
        private Label _summary;
        private HelpBox _profileErrors;
        private ToolbarSearchField _search;
        private Toggle _onlyProblems;
        private SerializedObject _selectedSerialized;
        private bool _refreshQueued;
        private string _detailsSignature;

        [MenuItem("Tools/Anvelop/Components/Asset Requirements")]
        public static void OpenWindow() => Open(null);

        public static void Open(ComponentRequirementsProfile profile)
        {
            var window = GetWindow<ComponentRequirementsWindow>("Asset Requirements");
            window.minSize = new Vector2(680, 480);
            if (profile != null) window._profile = profile;
            window.CreateGUI();
            window.Show();
        }

        private void OnEnable()
        {
            EditorApplication.projectChanged += QueueRefresh;
            EditorApplication.hierarchyChanged += QueueRefresh;
            Undo.undoRedoPerformed += QueueRefresh;
            ObjectChangeEvents.changesPublished += OnObjectsChanged;
        }

        private void OnDisable()
        {
            EditorApplication.projectChanged -= QueueRefresh;
            EditorApplication.hierarchyChanged -= QueueRefresh;
            Undo.undoRedoPerformed -= QueueRefresh;
            ObjectChangeEvents.changesPublished -= OnObjectsChanged;
            ReleaseDetails();
        }

        private void OnFocus() => QueueRefresh();
        private void OnObjectsChanged(ref ObjectChangeEventStream stream)
        {
            for (var i = 0; i < stream.length; i++)
                if (stream.GetEventType(i) == ObjectChangeKind.ChangeAssetObjectProperties
                    || (_profile != null && typeof(MonoBehaviour).IsAssignableFrom(_profile.AssetType)
                        && stream.GetEventType(i) == ObjectChangeKind.ChangeGameObjectOrComponentProperties))
                {
                    QueueRefresh();
                    return;
                }
        }

        private void QueueRefresh()
        {
            if (_refreshQueued || _list == null) return;
            _refreshQueued = true;
            rootVisualElement.schedule.Execute(() =>
            {
                _refreshQueued = false;
                Refresh();
            }).ExecuteLater(150);
        }

        public void CreateGUI()
        {
            ReleaseDetails();
            _refreshQueued = false;
            var root = rootVisualElement;
            root.Clear();
            ComponentsEditorUI.ApplyTheme(root);
            root.AddToClassList("acmp-requirements-window");
            var toolbar = new VisualElement();
            toolbar.AddToClassList("acmp-window-toolbar");
            var profileField = new ObjectField("Profile")
            {
                objectType = typeof(ComponentRequirementsProfile), allowSceneObjects = false, value = _profile
            };
            profileField.AddToClassList("acmp-window-profile");
            toolbar.Add(profileField);
            toolbar.Add(ComponentsEditorUI.Button("New profile", CreateProfile));
            toolbar.Add(ComponentsEditorUI.Button("Refresh", Refresh));
            root.Add(toolbar);
            _configuration = new VisualElement();
            root.Add(_configuration);
            profileField.RegisterValueChangedCallback(evt =>
            {
                _profile = evt.newValue as ComponentRequirementsProfile;
                _selectedAsset = null;
                ShowConfiguration();
                Refresh();
            });
            var filters = new VisualElement();
            filters.AddToClassList("acmp-window-toolbar");
            _search = new ToolbarSearchField { tooltip = "Search object name, asset path or scene hierarchy" };
            _search.AddToClassList("acmp-search");
            _onlyProblems = new Toggle("Only problems");
            _onlyProblems.AddToClassList("acmp-problems-filter");
            filters.Add(_search);
            filters.Add(_onlyProblems);
            _summary = ComponentsEditorUI.Text("", "acmp-requirements-summary");
            filters.Add(_summary);
            root.Add(filters);
            _profileErrors = new HelpBox("", HelpBoxMessageType.Warning);
            _profileErrors.AddToClassList("acmp-hidden");
            root.Add(_profileErrors);
            var body = new VisualElement();
            body.AddToClassList("acmp-requirements-body");
            _list = new ListView(_visible, 38, MakeAssetRow, BindAssetRow) { selectionType = SelectionType.Single };
            _list.AddToClassList("acmp-requirements-assets");
            _list.selectionChanged += selection =>
            {
                _selectedAsset = selection.OfType<ComponentRequirementsValidator.Result>().FirstOrDefault()?.Asset;
                ShowDetails();
            };
            body.Add(_list);
            _details = new ScrollView(ScrollViewMode.Vertical)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Hidden
            };
            _details.AddToClassList("acmp-requirements-details");
            body.Add(_details);
            root.Add(body);
            _search.RegisterValueChangedCallback(_ => ApplyFilter());
            _onlyProblems.RegisterValueChangedCallback(_ => ApplyFilter());
            ShowConfiguration();
            Refresh();
        }

        private void CreateProfile()
        {
            var path = EditorUtility.SaveFilePanelInProject("Create requirements profile", "ComponentRequirements", "asset",
                "Keep editor profiles in an Editor folder, outside Resources.", "Assets");
            if (string.IsNullOrEmpty(path)) return;
            _profile = CreateInstance<ComponentRequirementsProfile>();
            AssetDatabase.CreateAsset(_profile, path);
            AssetDatabase.SaveAssetIfDirty(_profile);
            CreateGUI();
        }

        private void ShowConfiguration()
        {
            _configuration.Unbind();
            _configuration.Clear();
            if (_profile == null)
            {
                _configuration.Add(new HelpBox("Select a profile or create a new one.", HelpBoxMessageType.Info));
                return;
            }
            var foldout = new Foldout { text = "Requirements", value = _showConfiguration };
            foldout.AddToClassList("acmp-configuration-foldout");
            foldout.RegisterValueChangedCallback(evt =>
            {
                if (evt.target == foldout) _showConfiguration = evt.newValue;
            });
            var scroll = new ScrollView(ScrollViewMode.Vertical)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Hidden
            };
            scroll.AddToClassList("acmp-requirements-config");
            var inspector = new InspectorElement(_profile);
            inspector.AddToClassList("acmp-profile-host");
            scroll.Add(inspector);
            foldout.Add(scroll);
            _configuration.Add(foldout);
        }

        private void Refresh()
        {
            if (_list == null) return;
            _results = ComponentRequirementsValidator.Scan(_profile);
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            var selected = _selectedAsset;
            var query = (_search.value ?? "").Trim();
            _visible.Clear();
            _visible.AddRange(_results.Where(result => result.Asset != null
                && (!_onlyProblems.value || !result.IsValid)
                && (query.Length == 0 || (result.Asset.name + " " + ComponentRequirementsValidator.GetLocation(result.Asset))
                    .IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)));
            _list.RefreshItems();
            var index = _visible.FindIndex(result => result.Asset == selected);
            if (index < 0 && _visible.Count > 0) index = 0;
            _list.SetSelectionWithoutNotify(index < 0 ? Array.Empty<int>() : new[] { index });
            _selectedAsset = index < 0 ? null : _visible[index].Asset;
            var errors = ComponentRequirementsValidator.ValidateProfile(_profile);
            _profileErrors.text = string.Join("\n", errors);
            _profileErrors.EnableInClassList("acmp-hidden", errors.Count == 0 || _profile == null);
            var problems = _results.Count(result => !result.IsValid);
            _summary.text = $"{_visible.Count} / {_results.Count}" + (problems > 0 ? $" · {problems} with issues" : "");
            _summary.tooltip = "Shown / total objects. Scans assets, prefabs, open scenes and Prefab Mode; closed scenes are excluded.";
            ShowDetails();
        }

        private static VisualElement MakeAssetRow()
        {
            var row = new VisualElement();
            row.AddToClassList("acmp-requirements-asset");
            var name = new Label { name = "assetName" };
            name.AddToClassList("acmp-row-title");
            row.Add(name);
            var status = ComponentsEditorUI.Text("", "acmp-badge");
            status.name = "assetStatus";
            row.Add(status);
            return row;
        }

        private void BindAssetRow(VisualElement row, int index)
        {
            var result = _visible[index];
            row.Q<Label>("assetName").text = result.Asset.name;
            row.tooltip = ComponentRequirementsValidator.GetLocation(result.Asset);
            var status = row.Q<Label>("assetStatus");
            status.text = result.Missing.Count > 0 ? $"{result.Missing.Count} missing" : "Issue";
            status.EnableInClassList("acmp-hidden", result.IsValid);
        }

        private void ReleaseDetails()
        {
            _detailsSignature = null;
            _details?.Unbind();
            _details?.Clear();
            _selectedSerialized?.Dispose();
            _selectedSerialized = null;
        }

        private void ShowDetails()
        {
            if (_selectedAsset == null || _profile == null)
            {
                ReleaseDetails();
                _details.Add(ComponentsEditorUI.Text("Select an object to view its components.", "acmp-muted"));
                return;
            }
            var result = ComponentRequirementsValidator.Validate(_profile, _selectedAsset);
            var signature = $"{_selectedAsset.GetInstanceID()}:{_selectedAsset.name}:{ComponentRequirementsValidator.GetLocation(_selectedAsset)}:"
                + _profile.ContainerPath + string.Join("|", _profile.GetRequirements(out _)
                    .Select(requirement => requirement.TypeName + ":" + requirement.Source.GetInstanceID() + ":" + requirement.Source.name))
                + string.Join("|", result.Errors);
            using (var serialized = new SerializedObject(_selectedAsset))
            {
                var property = ComponentRequirementsValidator.FindContainer(serialized, _profile.ContainerPath);
                if (property != null)
                {
                    var entries = ComponentEditorOperations.List(property);
                    for (var i = 0; i < entries.arraySize; i++)
                    {
                        var entry = entries.GetArrayElementAtIndex(i);
                        signature += $"|{entry.managedReferenceId}:{entry.managedReferenceFullTypename}";
                    }
                }
            }
            // Keep bound controls alive during ordinary field edits, preserving focus and foldouts.
            if (_detailsSignature == signature) return;
            ReleaseDetails();
            _detailsSignature = signature;
            var detailHeader = new VisualElement();
            detailHeader.AddToClassList("acmp-detail-header");
            var objectName = ComponentsEditorUI.Text(_selectedAsset.name, "acmp-row-title");
            objectName.tooltip = ComponentRequirementsValidator.GetLocation(_selectedAsset);
            detailHeader.Add(objectName);
            detailHeader.Add(ComponentsEditorUI.Button("Select", () =>
            {
                var selected = _selectedAsset is MonoBehaviour behaviour ? behaviour.gameObject : _selectedAsset;
                Selection.activeObject = selected;
                EditorGUIUtility.PingObject(selected);
            }));
            _details.Add(detailHeader);
            foreach (var error in result.Errors)
                _details.Add(new HelpBox(error, HelpBoxMessageType.Error));
            if (ComponentRequirementsValidator.ValidateProfile(_profile).Count > 0) return;
            _selectedSerialized = new SerializedObject(_selectedAsset);
            var container = ComponentRequirementsValidator.FindContainer(_selectedSerialized, _profile.ContainerPath);
            if (container == null) return;
            var list = ComponentEditorOperations.List(container);
            var fields = new VisualElement();
            var destinations = new Dictionary<Type, PropertyField>();
            for (var i = 0; i < list.arraySize; i++)
            {
                var element = list.GetArrayElementAtIndex(i);
                var type = element.managedReferenceValue?.GetType();
                if (type == null) continue;
                var field = new PropertyField(element, ObjectNames.NicifyVariableName(type.Name));
                field.tooltip = type.FullName;
                field.AddToClassList("acmp-component-field");
                fields.Add(field);
                if (!destinations.ContainsKey(type)) destinations.Add(type, field);
            }
            foreach (var requirement in _profile.GetRequirements(out _))
            {
                var type = ComponentRequirementsProfile.ResolveType(requirement.TypeName);
                var missing = result.Missing.Contains(type);
                var row = new VisualElement();
                row.AddToClassList("acmp-toolbar");
                row.Add(ComponentsEditorUI.Text(ObjectNames.NicifyVariableName(type.Name), "acmp-row-title"));
                if (missing) row.Add(ComponentsEditorUI.Text("Missing", "acmp-badge"));
                row.tooltip = type.FullName;
                if (requirement.Source != _profile)
                {
                    var inherited = ComponentsEditorUI.Button("From " + requirement.Source.name, () =>
                    {
                        Selection.activeObject = requirement.Source;
                        EditorGUIUtility.PingObject(requirement.Source);
                    });
                    inherited.tooltip = "Open the profile defining this inherited requirement";
                    row.Add(inherited);
                }
                var source = ComponentSourceNavigation.Find(type);
                var openScript = ComponentsEditorUI.Button("Open script", () => AssetDatabase.OpenAsset(source.script, source.line));
                openScript.SetEnabled(source.script != null);
                openScript.tooltip = source.script != null ? "Open the component declaration" : "No unambiguous source file found (the type may come from a DLL).";
                row.Add(openScript);
                if (missing)
                {
                    var add = ComponentsEditorUI.Button("Add", () => AddComponent(type));
                    add.SetEnabled(ComponentEditorOperations.Types.Contains(type) && ComponentRequirementsValidator.CanEdit(_selectedAsset));
                    add.tooltip = "Add a default instance. Configure its values afterwards. Supports Undo.";
                    row.Add(add);
                }
                else
                    row.Add(ComponentsEditorUI.Button("Go to component", () =>
                    {
                        var destination = destinations[type];
                        destination.Query<Foldout>().ForEach(foldout => foldout.value = true);
                        _details.schedule.Execute(() => _details.ScrollTo(destination));
                    }));
                _details.Add(row);
            }
            fields.AddToClassList("acmp-fields");
            fields.SetEnabled(ComponentRequirementsValidator.CanEdit(_selectedAsset));
            _details.Add(fields);
            fields.Bind(_selectedSerialized);
        }

        private void AddComponent(Type type)
        {
            if (_selectedAsset == null || _profile == null || !ComponentRequirementsValidator.CanEdit(_selectedAsset)) return;
            try
            {
                using (var serialized = new SerializedObject(_selectedAsset))
                {
                    var container = ComponentRequirementsValidator.FindContainer(serialized, _profile.ContainerPath);
                    if (container == null) return;
                    Undo.SetCurrentGroupName($"Add required {type.Name}");
                    ComponentEditorOperations.Add(container, type);
                }
                Refresh();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                _details.Add(new HelpBox($"Could not add {type.Name}: {exception.GetBaseException().Message}", HelpBoxMessageType.Error));
            }
        }
    }
}
