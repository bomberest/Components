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
        [SerializeField] private List<UnityEngine.Object> _selectedAssets = new List<UnityEngine.Object>();
        [SerializeField] private bool _selectionExplicitlyCleared;
        private UnityEngine.Object _selectedAsset => _selectedAssets.FirstOrDefault();
        [SerializeField] private bool _showConfiguration = false;
        private List<ComponentRequirementsValidator.Result> _results = new List<ComponentRequirementsValidator.Result>();
        private readonly List<ComponentRequirementsValidator.Result> _visible = new List<ComponentRequirementsValidator.Result>();
        private ListView _list;
        private ScrollView _details;
        private VisualElement _configuration;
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

        [MenuItem("Tools/Anvelop/Components/Asset Requirements")]
        public static void OpenWindow() => Open(null);

        public static void Open(ComponentRequirementsProfile profile)
        {
            var window = GetWindow<ComponentRequirementsWindow>("Component Validation");
            window.minSize = new Vector2(680, 480);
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
            window._selectedAssets = owners.Where(owner => owner != null).Distinct().ToList();
            window._selectionExplicitlyCleared = false;
            window.Refresh();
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
            _hasRefreshed = false;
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
                _selectedAssets.Clear();
                _selectionExplicitlyCleared = false;
                _hasRefreshed = false;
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
            var selectionToolbar = new VisualElement();
            selectionToolbar.AddToClassList("acmp-window-toolbar");
            selectionToolbar.Add(ComponentsEditorUI.Text("Selection", "acmp-muted"));
            void AddSelectionButton(string title, string name, Action action)
            {
                var button = ComponentsEditorUI.Button(title, action);
                button.name = name;
                button.tooltip = "Applies to visible objects, including the current search and Only problems filter";
                selectionToolbar.Add(button);
            }
            AddSelectionButton("All", "selectAll", () => SetSelection(Enumerable.Range(0, _visible.Count)));
            AddSelectionButton("None", "selectNone", () => SetSelection(Array.Empty<int>()));
            AddSelectionButton("Invert", "selectInvert", () => SetSelection(Enumerable.Range(0, _visible.Count)
                .Where(index => !_selectedAssets.Contains(_visible[index].Asset))));
            _selectionSummary = ComponentsEditorUI.Text("", "acmp-requirements-summary");
            selectionToolbar.Add(_selectionSummary);
            root.Add(selectionToolbar);
            _profileErrors = new HelpBox("", HelpBoxMessageType.Warning);
            _profileErrors.AddToClassList("acmp-hidden");
            root.Add(_profileErrors);
            var body = new TwoPaneSplitView(0, 240, TwoPaneSplitViewOrientation.Horizontal);
            body.AddToClassList("acmp-requirements-body");
            _list = new ListView(_visible, 34, MakeAssetRow, BindAssetRow) { selectionType = SelectionType.Multiple };
            _list.AddToClassList("acmp-requirements-assets");
            _list.selectionChanged += selection =>
            {
                if (_updatingSelection) return;
                var selected = new HashSet<UnityEngine.Object>(selection.OfType<ComponentRequirementsValidator.Result>().Select(result => result.Asset));
                _selectedAssets = _visible.Where(result => result.Asset != null && selected.Contains(result.Asset))
                    .Select(result => result.Asset).Distinct().ToList();
                _selectionExplicitlyCleared = _selectedAssets.Count == 0;
                UpdateSelectionSummary();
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
            _search.RegisterValueChangedCallback(_ => ApplyFilter(true));
            _onlyProblems.RegisterValueChangedCallback(_ => ApplyFilter(true));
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
            var foldout = new Foldout { text = "Requirements · profile settings", value = _showConfiguration };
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
            ApplyFilter(!_hasRefreshed);
            _hasRefreshed = true;
        }

        private void ApplyFilter(bool selectFirstIfEmpty = false)
        {
            var selected = new HashSet<UnityEngine.Object>(_selectedAssets);
            var query = (_search.value ?? "").Trim();
            _visible.Clear();
            _visible.AddRange(_results.Where(result => result.Asset != null
                && (!_onlyProblems.value || !result.IsValid)
                && (query.Length == 0 || (result.Asset.name + " " + ComponentRequirementsValidator.GetLocation(result.Asset))
                    .IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)));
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
            _summary.text = $"{_visible.Count} / {_results.Count}" + (problems > 0 ? $" · {problems} with issues" : "");
            _summary.tooltip = "Shown / total objects. Scans assets, prefabs, open scenes and Prefab Mode; closed scenes are excluded.";
            ShowDetails();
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
            status.text = result.Errors.Count > 0 ? "Error" : result.Missing.Count > 0 ? $"{result.Missing.Count} missing" : "Ready";
            status.EnableInClassList("acmp-status-issue", !result.IsValid);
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
            if (_selectedAssets.Count == 0 || _profile == null)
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
            var errors = ComponentRequirementsValidator.ValidateProfile(_profile);
            var signature = "multi:" + string.Join(",", _selectedAssets.Select(asset => asset.GetInstanceID()))
                + ":" + _profile.GetInstanceID() + ":" + _profile.ContainerPath + ":" + string.Join("|", errors);
            if (_detailsSignature == signature) return;
            ReleaseDetails();
            _detailsSignature = signature;
            var header = new VisualElement();
            header.AddToClassList("acmp-detail-header");
            header.Add(ComponentsEditorUI.Text(_selectedAssets.Count == 1 ? _selectedAsset.name : $"{_selectedAssets.Count} selected objects", "acmp-row-title"));
            header.Add(ComponentsEditorUI.Button("Select", () =>
                Selection.objects = _selectedAssets.Select(asset => asset is MonoBehaviour behaviour ? behaviour.gameObject : asset)
                    .Distinct().ToArray()));
            _details.Add(header);
            foreach (var error in errors) _details.Add(new HelpBox(error, HelpBoxMessageType.Error));
            if (errors.Count > 0) return;
            _selectedSerialized = new SerializedObject(_selectedAssets.ToArray());
            var container = ComponentRequirementsValidator.FindContainer(_selectedSerialized, _profile.ContainerPath);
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
