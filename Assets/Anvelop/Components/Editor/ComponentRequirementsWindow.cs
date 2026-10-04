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
        [SerializeField] private MonoScript _contextScript;
        [SerializeField] private string _contextContainerPath;
        [SerializeField] private List<UnityEngine.Object> _contextAssets = new List<UnityEngine.Object>();
        [SerializeField] private List<UnityEngine.Object> _selectedAssets = new List<UnityEngine.Object>();
        [SerializeField] private bool _selectionExplicitlyCleared;
        private UnityEngine.Object _selectedAsset => _selectedAssets.FirstOrDefault();
        [SerializeField] private bool _showConfiguration = false;
        [SerializeField] private string _query = "";
        [SerializeField] private bool _onlyProblemsEnabled;
        private List<ComponentRequirementsValidator.Result> _results = new List<ComponentRequirementsValidator.Result>();
        private readonly List<ComponentRequirementsValidator.Result> _visible = new List<ComponentRequirementsValidator.Result>();
        private ListView _list;
        private ScrollView _details;
        private VisualElement _configuration;
        private ComponentRequirementsProfile _configurationProfile;
        private ComponentRequirementsProfileEditor _configurationEditor;
        private SerializedObject _configurationOwners;
        private ComponentMultiEditSession _configurationSession;
        private string _configurationOwnersKey;
        private Button _objectsTab;
        private Button _requirementsTab;
        private Label _summary;
        private Label _selectionSummary;
        private bool _updatingSelection;
        private bool _hasRefreshed;
        private HelpBox _profileErrors;
        private ToolbarSearchField _search;
        private Toggle _onlyProblems;
        private SerializedObject _selectedSerialized;
        private bool _refreshQueued;
        private string _detailsSignature;
        private Label _emptyResults;
        private readonly List<ComponentRequirementsProfile> _profiles = new List<ComponentRequirementsProfile>();
        private ListView _profileList;
        private Label _profilesTitle;
        private Label _emptyProfiles;
        private bool _profilesDirty = true;
        private ScrollView _inheritance;
        private string _inheritanceSignature;

        [MenuItem("Tools/Anvelop/Components/Asset Requirements")]
        public static void OpenWindow() => Open(null);

        public static void Open(ComponentRequirementsProfile profile)
        {
            var window = GetWindow<ComponentRequirementsWindow>("Component Validation");
            window.minSize = new Vector2(680, 400);
            window._contextScript = null;
            window._contextContainerPath = null;
            window._contextAssets.Clear();
            if (profile != null && window._profile != profile)
            {
                window._profile = profile;
                window._selectedAssets.Clear();
                window._selectionExplicitlyCleared = false;
            }
            window.CreateGUI();
            window.Show();
        }

        internal static void OpenForSelection(ComponentRequirementsProfile profile, UnityEngine.Object[] owners)
        {
            Open(profile);
            var window = GetWindow<ComponentRequirementsWindow>();
            window._search.SetValueWithoutNotify("");
            window._onlyProblems.SetValueWithoutNotify(false);
            window._onlyProblems.RemoveFromClassList("acmp-validation-problems-active");
            window._query = "";
            window._onlyProblemsEnabled = false;
            window._selectedAssets = owners.Where(owner => owner != null).Distinct().ToList();
            window._selectionExplicitlyCleared = false;
            window.SetInspectorMode(false);
            window.Refresh();
        }

        internal static void OpenForOwners(UnityEngine.Object[] owners, string containerPath, bool requirements)
        {
            var targets = owners?.Where(owner => owner != null).Distinct().ToList();
            if (targets == null || targets.Count == 0) return;
            var script = ComponentRequirementsNavigation.GetOwnerScript(targets[0]);
            if (script == null) return;
            var type = targets[0].GetType();
            var path = ComponentContainerPaths.Resolve(type, containerPath);
            var window = GetWindow<ComponentRequirementsWindow>("Component Validation");
            // Keep the user's choice when several profiles match this inspector.
            if (window._profile == null || !window._profile.IsValidationProfile || window._profile.AssetType != type || window._profile.ContainerPath != path)
                window._profile = ComponentRequirementsNavigation.FindProfiles(type, path).FirstOrDefault();
            window._contextScript = script;
            window._contextContainerPath = path;
            window._contextAssets = new List<UnityEngine.Object>(targets);
            window._query = "";
            window._onlyProblemsEnabled = false;
            window._selectedAssets = targets;
            window._selectionExplicitlyCleared = false;
            window._showConfiguration = requirements;
            window.CreateGUI();
            window.Show();
        }

        private void OnEnable()
        {
            EditorApplication.projectChanged += ProfilesChanged;
            EditorApplication.hierarchyChanged += QueueRefresh;
            Undo.undoRedoPerformed += QueueRefresh;
            ObjectChangeEvents.changesPublished += OnObjectsChanged;
            ComponentsTableThemes.Changed += ThemeChanged;
        }

        private void OnDisable()
        {
            EditorApplication.projectChanged -= ProfilesChanged;
            EditorApplication.hierarchyChanged -= QueueRefresh;
            Undo.undoRedoPerformed -= QueueRefresh;
            ObjectChangeEvents.changesPublished -= OnObjectsChanged;
            ComponentsTableThemes.Changed -= ThemeChanged;
            ReleaseConfiguration();
            ReleaseDetails();
        }

        private void OnFocus() => QueueRefresh();
        private void ProfilesChanged() { _profilesDirty = true; QueueRefresh(); }
        private void ThemeChanged() => ComponentsTableThemes.Apply(rootVisualElement);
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
                if (_profilesDirty) RefreshProfiles();
                RefreshResults();
            }).ExecuteLater(150);
        }

        public void CreateGUI()
        {
            ReleaseConfiguration();
            ReleaseDetails();
            _refreshQueued = false;
            _hasRefreshed = false;
            _inheritanceSignature = null;
            var root = rootVisualElement;
            root.Clear();
            ComponentsTableThemes.Apply(root);
            root.AddToClassList("acmp-requirements-window");
            minSize = new Vector2(680, 400);
            var menu = CreateMenuBar();
            root.Add(menu);
            var menuTools = new VisualElement { name = "validationMenuTools" };
            menuTools.AddToClassList("acmp-table-menu-tools");
            menu.Add(menuTools);
            var refresh = ComponentsEditorUI.Button("Refresh", Refresh);
            refresh.name = "validationRefresh";
            menuTools.Add(refresh);
            _configuration = new VisualElement { name = "validationConfiguration" };
            _configuration.AddToClassList("acmp-validation-configuration");
            var filters = new VisualElement { name = "validationToolbar" };
            filters.AddToClassList("acmp-window-toolbar");
            filters.AddToClassList("acmp-validation-tools");
            _search = new ToolbarSearchField { name = "validationFilter", value = _query,
                tooltip = "Search object name, asset path or scene hierarchy. Space-separated words must all match." };
            _search.AddToClassList("acmp-search");
            _onlyProblems = new ToolbarToggle { name = "onlyProblems", text = "Only problems", value = _onlyProblemsEnabled,
                tooltip = "Show objects with missing required components or validation errors." };
            _onlyProblems.AddToClassList("acmp-problems-filter");
            _onlyProblems.EnableInClassList("acmp-validation-problems-active", _onlyProblemsEnabled);
            filters.Add(_search);
            filters.Add(_onlyProblems);
            root.Add(filters);
            _inheritance = new ScrollView(ScrollViewMode.Horizontal)
            {
                name = "validationInheritance", horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                verticalScrollerVisibility = ScrollerVisibility.Hidden,
                tooltip = "Requirements inheritance · Scroll horizontally to see the full path. Click a parent to validate it."
            };
            _inheritance.AddToClassList("acmp-validation-inheritance");
            _inheritance.contentContainer.AddToClassList("acmp-validation-inheritance-path");
            root.Add(_inheritance);
            _profileErrors = new HelpBox("", HelpBoxMessageType.Warning);
            _profileErrors.AddToClassList("acmp-hidden");
            root.Add(_profileErrors);
            var workspace = new TwoPaneSplitView(0, 180, TwoPaneSplitViewOrientation.Horizontal) { name = "validationWorkspace" };
            workspace.AddToClassList("acmp-requirements-body");
            workspace.Add(CreateProfilesPane());
            var body = new TwoPaneSplitView(0, 200, TwoPaneSplitViewOrientation.Horizontal);
            body.AddToClassList("acmp-requirements-body");
            var resultsPane = new VisualElement { name = "validationResults" };
            resultsPane.AddToClassList("acmp-validation-results");
            var listHeader = ComponentsEditorUI.Text("Objects · Status", "acmp-validation-pane-title");
            resultsPane.Add(listHeader);
            _list = new ListView(_visible, 28, MakeAssetRow, BindAssetRow)
            { name = "validationList", selectionType = SelectionType.Multiple, showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly };
            _list.AddToClassList("acmp-requirements-assets");
            _list.selectionChanged += selection =>
            {
                if (_updatingSelection) return;
                var selected = new HashSet<UnityEngine.Object>(selection.OfType<ComponentRequirementsValidator.Result>().Select(result => result.Asset));
                _selectedAssets = _visible.Where(result => result.Asset != null && selected.Contains(result.Asset))
                    .Select(result => result.Asset).Distinct().ToList();
                _selectionExplicitlyCleared = _selectedAssets.Count == 0;
                if (_showConfiguration) SetInspectorMode(false);
                UpdateSelectionSummary();
                ShowDetails();
            };
            resultsPane.Add(_list);
            _emptyResults = ComponentsEditorUI.Text("", "acmp-validation-empty");
            _emptyResults.name = "validationEmptyResults";
            _emptyResults.AddToClassList("acmp-muted");
            resultsPane.Add(_emptyResults);
            body.Add(resultsPane);
            var inspector = new VisualElement { name = "validationInspector" };
            inspector.AddToClassList("acmp-validation-inspector");
            var tabs = new VisualElement { name = "validationInspectorTabs" };
            tabs.AddToClassList("acmp-inspector-tabs");
            _objectsTab = new Button(() => SetInspectorMode(false))
            { name = "validationObjectsTab", text = "Inspector", tooltip = "Edit components of the selected objects." };
            _requirementsTab = new Button(() => SetInspectorMode(true))
            { name = "validationRequirementsTab", text = "Requirements", tooltip = "Edit the selected requirements profile: parent, required components and target script." };
            _objectsTab.AddToClassList("acmp-inspector-tab");
            _requirementsTab.AddToClassList("acmp-inspector-tab");
            tabs.Add(_objectsTab); tabs.Add(_requirementsTab);
            inspector.Add(tabs);
            _details = new ScrollView(ScrollViewMode.Vertical)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Hidden
            };
            _details.AddToClassList("acmp-requirements-details");
            inspector.Add(_details);
            inspector.Add(_configuration);
            body.Add(inspector);
            workspace.Add(body);
            root.Add(workspace);
            var status = new VisualElement { name = "validationStatusBar" };
            status.AddToClassList("acmp-table-status");
            _summary = ComponentsEditorUI.Text("", "acmp-requirements-summary");
            _summary.name = "validationSummary";
            _summary.AddToClassList("acmp-muted");
            _selectionSummary = ComponentsEditorUI.Text("", "acmp-requirements-summary");
            _selectionSummary.name = "validationSelectionSummary";
            _selectionSummary.AddToClassList("acmp-muted");
            status.Add(_summary); status.Add(_selectionSummary);
            root.Add(status);
            _search.RegisterValueChangedCallback(evt => { _query = evt.newValue; ApplyFilter(); });
            _onlyProblems.RegisterValueChangedCallback(evt =>
            {
                _onlyProblemsEnabled = evt.newValue;
                _onlyProblems.EnableInClassList("acmp-validation-problems-active", evt.newValue);
                ApplyFilter();
            });
            ShowConfiguration();
            Refresh();
        }

        private VisualElement CreateProfilesPane()
        {
            var pane = new VisualElement { name = "validationProfilesPane" };
            pane.AddToClassList("acmp-validation-profiles");
            _profilesTitle = ComponentsEditorUI.Text("Requirements", "acmp-validation-pane-title");
            pane.Add(_profilesTitle);
            _profileList = new ListView(_profiles, 28, () =>
            {
                var label = ComponentsEditorUI.Text("", "acmp-validation-profile-name");
                return label;
            }, (element, index) =>
            {
                var profile = _profiles[index];
                ((Label)element).text = string.IsNullOrEmpty(profile.name) ? "Unsaved requirements" : profile.name;
                if (!profile.IsValidationProfile) ((Label)element).text += " · Requirements only";
                var path = AssetDatabase.GetAssetPath(profile);
                element.tooltip = (string.IsNullOrEmpty(path) ? "Unsaved requirements profile" : path)
                    + (profile.IsValidationProfile ? "\nTarget: " + (profile.AssetType?.Name ?? "Not configured")
                        : "\nProvides inherited requirements only; does not validate objects.");
            })
            { name = "validationProfiles", selectionType = SelectionType.Single, showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly };
            _profileList.AddToClassList("acmp-requirements-assets");
            _profileList.selectionChanged += selection =>
            {
                var profile = selection.OfType<ComponentRequirementsProfile>().FirstOrDefault();
                if (profile == null)
                {
                    var index = _profiles.IndexOf(_profile);
                    _profileList.SetSelectionWithoutNotify(index < 0 ? Array.Empty<int>() : new[] { index });
                    return;
                }
                if (_profile == profile) return;
                SetProfile(profile);
                RefreshResults();
            };
            pane.Add(_profileList);
            _emptyProfiles = ComponentsEditorUI.Text("No requirements profiles.\nCreate one through File → New requirements profile.", "acmp-validation-empty");
            _emptyProfiles.name = "validationEmptyProfiles";
            _emptyProfiles.AddToClassList("acmp-muted");
            pane.Add(_emptyProfiles);
            return pane;
        }

        private void SetProfile(ComponentRequirementsProfile profile)
        {
            _profile = profile;
            _selectedAssets.Clear();
            _selectionExplicitlyCleared = false;
            _hasRefreshed = false;
            ShowConfiguration();
        }

        private void ShowInheritance()
        {
            _inheritance.EnableInClassList("acmp-hidden", _profile == null);
            if (_profile == null) { _inheritanceSignature = null; _inheritance.Clear(); return; }
            var chain = new List<ComponentRequirementsProfile>();
            var visited = new HashSet<ComponentRequirementsProfile>();
            for (var current = _profile; current != null && visited.Add(current); current = current.Parent) chain.Add(current);
            chain.Reverse();
            _profile.GetRequirements(out var error);
            var signature = string.Join("/", chain.Select(profile => profile.EditorId() + ":" + profile.name + ":" + AssetDatabase.GetAssetPath(profile))) + ":" + error;
            if (_inheritanceSignature == signature) return;
            _inheritanceSignature = signature;
            _inheritance.Clear();
            var prefix = ComponentsEditorUI.Text("Requirements:", "acmp-muted");
            prefix.AddToClassList("acmp-validation-inheritance-prefix");
            _inheritance.Add(prefix);
            var first = true;
            foreach (var profile in chain)
            {
                if (!first)
                {
                    var separator = ComponentsEditorUI.Text("›", "acmp-muted");
                    separator.AddToClassList("acmp-validation-inheritance-separator");
                    _inheritance.Add(separator);
                }
                first = false;
                var name = string.IsNullOrEmpty(profile.name) ? "Unsaved requirements" : profile.name;
                var path = AssetDatabase.GetAssetPath(profile);
                if (profile == _profile)
                {
                    var label = ComponentsEditorUI.Text(name, "acmp-validation-inheritance-current");
                    label.userData = profile; label.tooltip = path;
                    _inheritance.Add(label);
                }
                else
                {
                    var button = ComponentsEditorUI.Button(name, () =>
                    {
                        if (profile == null) return;
                        SetProfile(profile); Refresh();
                    });
                    button.userData = profile;
                    button.tooltip = (profile.IsValidationProfile ? "Validate this parent profile\n" : "Edit inherited requirements\n") + path;
                    button.AddToClassList("acmp-validation-ancestor");
                    _inheritance.Add(button);
                }
            }
            if (error != null)
            {
                var warning = ComponentsEditorUI.Text(error.StartsWith("Missing parent", StringComparison.Ordinal)
                    ? "Missing parent" : "Inheritance cycle", "acmp-warn-text");
                warning.name = "validationInheritanceError"; warning.tooltip = error;
                warning.AddToClassList("acmp-validation-inheritance-warning");
                _inheritance.Add(warning);
            }
        }

        private void RefreshProfiles()
        {
            _profilesDirty = false;
            _profiles.Clear();
            _profiles.AddRange(AssetDatabase.FindAssets("t:ComponentRequirementsProfile")
                .Select(AssetDatabase.GUIDToAssetPath).Distinct()
                .SelectMany(path => AssetDatabase.LoadAllAssetsAtPath(path).OfType<ComponentRequirementsProfile>()));
            if (_profile != null && !_profiles.Contains(_profile)) _profiles.Add(_profile);
            _profiles.Sort((left, right) =>
            {
                var order = ComponentsTableWindow.CompareNaturalText(left.name, right.name);
                return order != 0 ? order : string.Compare(AssetDatabase.GetAssetPath(left), AssetDatabase.GetAssetPath(right), StringComparison.OrdinalIgnoreCase);
            });
            var next = _profile != null && _profiles.Contains(_profile) ? _profile
                : _contextScript != null ? _profiles.FirstOrDefault(profile => profile.IsValidationProfile
                    && profile.AssetType == _contextScript.GetClass() && profile.ContainerPath == _contextContainerPath)
                : _profiles.FirstOrDefault(profile => profile.IsValidationProfile) ?? _profiles.FirstOrDefault();
            if (_profile != next || next == null && !ReferenceEquals(_profile, null)) SetProfile(next);
            _profileList.RefreshItems();
            var index = _profiles.IndexOf(_profile);
            _profileList.SetSelectionWithoutNotify(index < 0 ? Array.Empty<int>() : new[] { index });
            _profilesTitle.text = $"Requirements · {_profiles.Count}";
            _emptyProfiles.EnableInClassList("acmp-hidden", _profiles.Count > 0);
            if (index >= 0) _profileList.ScrollToItem(index);
        }

        private Toolbar CreateMenuBar()
        {
            var bar = new Toolbar { name = "validationMenuBar" };
            bar.AddToClassList("acmp-table-menu-bar");
            ToolbarMenu Menu(string title)
            {
                var menu = new ToolbarMenu { text = title, name = "validationMenu:" + title };
                bar.Add(menu); return menu;
            }
            var file = Menu("File");
            file.menu.AppendAction("New requirements profile…", _ => CreateProfile());
            file.menu.AppendSeparator();
            file.menu.AppendAction("Refresh", _ => Refresh());
            var edit = Menu("Edit");
            edit.menu.AppendAction("Undo", _ => Undo.PerformUndo());
            edit.menu.AppendAction("Redo", _ => Undo.PerformRedo());
            var selection = Menu("Selection");
            DropdownMenuAction.Status HasRows(DropdownMenuAction _) => _visible.Count > 0
                ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled;
            DropdownMenuAction.Status HasSelection(DropdownMenuAction _) => _selectedAssets.Count > 0
                ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled;
            selection.menu.AppendAction("All objects", _ => SetSelection(Enumerable.Range(0, _visible.Count)), HasRows);
            selection.menu.AppendAction("No objects", _ => SetSelection(Array.Empty<int>()), HasSelection);
            selection.menu.AppendAction("Invert objects", _ => SetSelection(Enumerable.Range(0, _visible.Count)
                .Where(index => !_selectedAssets.Contains(_visible[index].Asset))), HasRows);
            selection.menu.AppendSeparator();
            selection.menu.AppendAction("Select in Unity", _ => Selection.objects = _selectedAssets
                .Where(asset => asset != null).Select(asset => asset is MonoBehaviour behaviour ? behaviour.gameObject : asset)
                .Distinct().ToArray(), HasSelection);
            var view = Menu("View");
            view.menu.AppendAction("Only problems", _ => _onlyProblems.value = !_onlyProblems.value,
                _ => _onlyProblemsEnabled ? DropdownMenuAction.Status.Normal | DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
            view.menu.AppendSeparator();
            foreach (var theme in ComponentsTableThemes.Choices)
                view.menu.AppendAction("Theme/" + theme.Label, _ => ComponentsTableThemes.Set(theme.Id),
                    _ => theme == ComponentsTableThemes.Current ? DropdownMenuAction.Status.Normal | DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
            Menu("Help").menu.AppendAction("Validation controls", _ => EditorUtility.DisplayDialog("Component Validation",
                "Choose a requirements profile in the list on the left. The Requirements path above results shows its inheritance; click an ancestor to validate that profile.\n\n" +
                "Create a profile through File → New requirements profile.\n\n" +
                "Search by object name or path; separate words with spaces. Only problems shows missing components and errors.\n\n" +
                "Use Ctrl/Cmd-click or Shift-click to select several objects. Selection → All objects and Invert objects apply to the filtered list.\n\n" +
                "Edit components in the Inspector on the right. Add supplies a missing required component to the selected objects. Changes support Undo/Redo.\n\n" +
                "The Requirements tab on the right edits the selected profile's parent and required components. From… opens the profile defining an inherited requirement. Themes are shared with Components Table.\n\n" +
                "Refresh scans assets, prefabs, open scenes and Prefab Mode. Closed scenes are excluded.", "Close"));
            return bar;
        }

        private void CreateProfile()
        {
            var name = _contextScript != null ? _contextScript.GetClass().Name + "Requirements" : "ComponentRequirements";
            var path = EditorUtility.SaveFilePanelInProject("Create requirements profile", name, "asset",
                "Keep editor profiles in an Editor folder, outside Resources.", "Assets");
            if (string.IsNullOrEmpty(path)) return;
            _profile = CreateInstance<ComponentRequirementsProfile>();
            if (_contextScript != null)
                using (var serialized = new SerializedObject(_profile))
                {
                    serialized.FindProperty("_assetScript").objectReferenceValue = _contextScript;
                    serialized.FindProperty("_containerPath").stringValue = _contextContainerPath;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
            _showConfiguration = true;
            AssetDatabase.CreateAsset(_profile, path);
            AssetDatabase.SaveAssetIfDirty(_profile);
            CreateGUI();
        }

        private void SetInspectorMode(bool requirements)
        {
            _showConfiguration = requirements;
            ShowConfiguration();
            if (!requirements) ShowDetails();
        }

        private void ReleaseConfiguration()
        {
            _configuration?.Unbind();
            _configuration?.Clear();
            if (_configurationEditor != null) DestroyImmediate(_configurationEditor);
            _configurationEditor = null;
            _configurationProfile = null;
            _configurationSession?.Dispose();
            _configurationSession = null;
            _configurationOwners?.Dispose();
            _configurationOwners = null;
            _configurationOwnersKey = null;
        }

        private void ShowConfiguration()
        {
            if (_profile != null && !_profile.IsValidationProfile) _showConfiguration = true;
            _objectsTab?.EnableInClassList("acmp-inspector-tab-active", !_showConfiguration);
            _objectsTab?.SetEnabled(_profile == null || _profile.IsValidationProfile);
            _requirementsTab?.EnableInClassList("acmp-inspector-tab-active", _showConfiguration);
            _requirementsTab?.SetEnabled(true);
            _details?.EnableInClassList("acmp-hidden", _showConfiguration);
            _configuration.EnableInClassList("acmp-hidden", !_showConfiguration);
            var path = _profile != null ? _profile.ContainerPath : _contextContainerPath;
            var ownersKey = path + ":" + string.Join(",", _selectedAssets.Where(asset => asset != null).Select(asset => asset.EditorId()));
            if (_configurationProfile != _profile || _profile == null && !ReferenceEquals(_configurationProfile, null)
                || _configurationOwnersKey != ownersKey) ReleaseConfiguration();
            if (!_showConfiguration) return;
            if (_configuration.childCount > 0)
            {
                var title = _configuration.Q<Label>("validationRequirementsTitle");
                if (title != null) title.text = string.IsNullOrEmpty(_profile?.name) ? "Requirements profile" : _profile.name;
                return;
            }
            _configurationProfile = _profile;
            _configurationOwnersKey = ownersKey;
            if (_selectedAssets.Count > 0 && !string.IsNullOrEmpty(path))
            {
                _configurationOwners = new SerializedObject(_selectedAssets.ToArray());
                var container = ComponentRequirementsValidator.FindContainer(_configurationOwners, path);
                if (container != null)
                {
                    _configuration.Add(ComponentsEditorUI.Text(_selectedAssets.Count == 1 ? _selectedAsset.name : $"{_selectedAssets.Count} selected objects", "acmp-section-title"));
                    _configuration.Add(CreateRequirementsSettings(container));
                }
            }
            if (_profile == null)
            {
                _configuration.Add(new HelpBox(_contextScript != null
                    ? "No type requirements profile is defined for these objects. Configure local requirements above, or create a type profile."
                    : "Choose a requirements profile in the left list, or create a new one.", HelpBoxMessageType.Info));
                var create = ComponentsEditorUI.Button("New profile", CreateProfile);
                _configuration.Add(create);
                return;
            }
            var heading = ComponentsEditorUI.Text(string.IsNullOrEmpty(_profile.name) ? "Requirements profile" : _profile.name, "acmp-section-title");
            heading.name = "validationRequirementsTitle";
            _configuration.Add(heading);
            var scroll = new ScrollView(ScrollViewMode.Vertical)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Hidden
            };
            scroll.AddToClassList("acmp-requirements-config");
            _configurationEditor = (ComponentRequirementsProfileEditor)UnityEditor.Editor.CreateEditor(_profile);
            _configurationEditor.NavigateToProfile = profile =>
            {
                if (profile == null) return;
                SetProfile(profile); Refresh();
            };
            var inspector = new InspectorElement(_configurationEditor);
            inspector.AddToClassList("acmp-profile-host");
            scroll.Add(inspector);
            _configuration.Add(scroll);
        }

        private void Refresh()
        {
            if (_list == null) return;
            RefreshProfiles();
            RefreshResults();
        }

        private VisualElement CreateRequirementsSettings(SerializedProperty container)
        {
            var root = new VisualElement();
            root.AddToClassList("acmp-system-component");
            var content = new VisualElement();
            root.Add(content);
            var serialized = container.serializedObject;
            var path = container.propertyPath;
            string signature = null;
            void RefreshSettings()
            {
                if (serialized.targetObject == null) return;
                var present = new List<UnityEngine.Object>();
                var shared = false;
                foreach (var owner in serialized.targetObjects.Where(owner => owner != null))
                    using (var source = new SerializedObject(owner))
                    {
                        var current = ComponentRequirementsValidator.FindContainer(source, path);
                        var settings = current == null ? null : ComponentEditorOperations.Find(current, typeof(RequirementsComponent));
                        if (settings == null) continue;
                        present.Add(owner);
                        shared |= settings.managedReferenceValue is SharedComponentReference;
                    }
                var next = string.Join(",", present.Select(owner => owner.EditorId())) + ":" + shared;
                if (signature == next) { _configurationSession?.Sync(); return; }
                signature = next;
                content.Unbind(); content.Clear();
                _configurationSession?.Dispose();
                _configurationSession = null;
                if (present.Count == 0)
                {
                    content.Add(new HelpBox("Requirements are determined by type. Add a system Requirements component to choose a local profile or change this mode.", HelpBoxMessageType.Info));
                }
                else
                {
                    var session = new ComponentMultiEditSession(present.ToArray(), path, typeof(RequirementsComponent));
                    _configurationSession = session;
                    session.Property.isExpanded = true;
                    var field = new PropertyField(session.Property, "System / Requirements");
                    field.SetEnabled(!session.IsReadOnly && present.All(ComponentRequirementsValidator.CanEdit));
                    content.Add(field);
                    field.Bind(session.Serialized);
                    field.RegisterCallback<SerializedPropertyChangeEvent>(evt => session.Commit(evt.changedProperty.propertyPath));
                    if (present.Count < serialized.targetObjects.Length)
                        content.Add(ComponentsEditorUI.Text($"Requirements component: {present.Count}/{serialized.targetObjects.Length} objects", "acmp-muted"));
                }
                if (present.Count < serialized.targetObjects.Length)
                {
                    var add = ComponentsEditorUI.Button("+ Add requirements component", () =>
                        ComponentEditorOperations.Add(serialized.targetObjects, path, typeof(RequirementsComponent)));
                    add.SetEnabled(serialized.targetObjects.Any(ComponentRequirementsValidator.CanEdit));
                    content.Add(add);
                }
            }
            root.TrackSerializedObjectValue(serialized, _ => RefreshSettings());
            RefreshSettings();
            return root;
        }

        private void RefreshResults()
        {
            ShowConfiguration();
            ShowInheritance();
            _profileList.RefreshItems();
            _results = _profile == null && _contextScript != null
                ? _contextAssets.Where(asset => asset != null).Distinct()
                    .Select(asset => ComponentRequirementsValidator.Validate(asset, _contextContainerPath)).ToList()
                : ComponentRequirementsValidator.Scan(_profile);
            ApplyFilter(!_hasRefreshed);
            _hasRefreshed = true;
        }

        private void ApplyFilter(bool selectFirstIfEmpty = false)
        {
            var selected = new HashSet<UnityEngine.Object>(_selectedAssets);
            var words = (_search.value ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            _visible.Clear();
            _visible.AddRange(_results.Where(result => result.Asset != null
                && (!_onlyProblems.value || !result.IsValid)
                && MatchesSearch(result, words)).OrderBy(result => result.Asset.name,
                    Comparer<string>.Create(ComponentsTableWindow.CompareNaturalText))
                .ThenBy(result => ComponentRequirementsValidator.GetLocation(result.Asset), StringComparer.OrdinalIgnoreCase));
            var indices = Enumerable.Range(0, _visible.Count).Where(index => selected.Contains(_visible[index].Asset)).ToArray();
            if (indices.Length == 0 && selectFirstIfEmpty && !_selectionExplicitlyCleared && _visible.Count > 0) indices = new[] { 0 };
            _updatingSelection = true;
            try
            {
                _list.RefreshItems();
                _list.SetSelectionWithoutNotify(indices);
                _selectedAssets = indices.Select(index => _visible[index].Asset).ToList();
            }
            finally { _updatingSelection = false; }
            UpdateSelectionSummary();
            var errors = ComponentRequirementsValidator.ValidateProfile(_profile);
            _profileErrors.text = string.Join("\n", errors);
            _profileErrors.EnableInClassList("acmp-hidden", errors.Count == 0 || _profile == null);
            var problems = _results.Count(result => !result.IsValid);
            _summary.text = $"{_visible.Count} / {_results.Count} objects" + (problems > 0 ? $" · {problems} with issues" : "");
            if (_profile == null && _contextScript != null && _results.All(result => !result.HasRequirements)) _summary.text += " · No requirements";
            if (_profile != null && !_profile.IsValidationProfile) _summary.text += " · Requirements only";
            _summary.tooltip = "Shown / total objects. Scans assets, prefabs, open scenes and Prefab Mode; closed scenes are excluded.";
            _emptyResults.text = _profile == null && _contextScript == null ? "Choose a requirements profile."
                : _profile == null && _results.All(result => !result.HasRequirements) ? _onlyProblems.value && words.Length == 0
                    ? "No requirements are defined for these objects." : "No objects match the current filters."
                : errors.Count > 0 ? "Fix the requirements profile to validate objects."
                : !_profile.IsValidationProfile ? "This profile provides requirements to children only. Select a child Validation profile to validate objects."
                : _results.Count == 0 ? "No matching objects found for this profile."
                : _onlyProblems.value && words.Length == 0 ? "No validation problems found."
                : "No objects match the current filters.";
            _emptyResults.EnableInClassList("acmp-hidden", _visible.Count > 0);
            ShowDetails();
        }

        private static bool MatchesSearch(ComponentRequirementsValidator.Result result, string[] words)
        {
            if (words.Length == 0) return true;
            var text = result.Asset.name + " " + ComponentRequirementsValidator.GetLocation(result.Asset);
            return words.All(word => text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void SetSelection(IEnumerable<int> indices)
        {
            var selected = indices.ToArray();
            _list.SetSelectionWithoutNotify(selected);
            _selectedAssets = selected.Select(index => _visible[index].Asset).ToList();
            _selectionExplicitlyCleared = _selectedAssets.Count == 0;
            UpdateSelectionSummary();
            ShowDetails();
        }

        private void UpdateSelectionSummary() => _selectionSummary.text = $"{_selectedAssets.Count} selected";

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
            status.text = result.Errors.Count > 0 ? "Error" : result.Missing.Count > 0 ? $"{result.Missing.Count} missing"
                : result.RequirementsMode == ComponentRequirementsMode.None ? "Requirements disabled"
                : !result.HasRequirements ? "No requirements" : "Ready";
            status.EnableInClassList("acmp-status-issue", !result.IsValid);
            status.EnableInClassList("acmp-warn-text", !result.IsValid);
            status.tooltip = !result.HasRequirements && result.IsValid ? "No requirements are active for this container. Its components are still editable."
                : string.Join("\n", result.Errors.Concat(result.Missing.Select(type => "Missing: " + ObjectNames.NicifyVariableName(type.Name))));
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
            if (_selectedAssets.Count == 0 || _profile == null && _contextScript == null)
            {
                ReleaseDetails();
                _details.Add(ComponentsEditorUI.Text("Select objects to inspect and edit their components.", "acmp-empty-title"));
                return;
            }
            ShowSelectedDetails();
        }

        private void ShowSelectedDetails()
        {
            // Component value changes must not rebuild the editor and steal keyboard focus.
            var errors = _profile != null ? ComponentRequirementsValidator.ValidateProfile(_profile) : new List<string>();
            var path = _profile != null ? _profile.ContainerPath : _contextContainerPath;
            var signature = "multi:" + string.Join(",", _selectedAssets.Select(asset => asset.EditorId()))
                + ":" + _profile.EditorId() + ":" + path + ":" + string.Join("|", errors);
            signature += ":" + _results.Where(result => _selectedAssets.Contains(result.Asset)).All(result => !result.HasRequirements);
            if (_detailsSignature == signature) return;
            ReleaseDetails();
            _detailsSignature = signature;
            var header = new VisualElement();
            header.AddToClassList("acmp-detail-header");
            header.Add(ComponentsEditorUI.Text(_selectedAssets.Count == 1 ? _selectedAsset.name : $"{_selectedAssets.Count} selected objects", "acmp-row-title"));
            _details.Add(header);
            if (_profile == null && _results.Where(result => _selectedAssets.Contains(result.Asset)).All(result => !result.HasRequirements))
                _details.Add(new HelpBox("No requirements profile is defined for these objects. Their components are shown without requirements validation.", HelpBoxMessageType.Info)
                    { name = "validationNoRequirements" });
            foreach (var error in errors) _details.Add(new HelpBox(error, HelpBoxMessageType.Error));
            if (errors.Count > 0) return;
            _selectedSerialized = new SerializedObject(_selectedAssets.ToArray());
            var container = ComponentRequirementsValidator.FindContainer(_selectedSerialized, path);
            if (container == null)
            {
                _details.Add(new HelpBox("The selected objects do not share this Components field.", HelpBoxMessageType.Error));
                return;
            }
            container.isExpanded = true;
            _details.Add(ComponentsMultiEditor.CreateGUI(container, _profile));
        }

    }
}
