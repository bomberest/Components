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
        private List<ComponentRequirementsValidator.Result> _results = new List<ComponentRequirementsValidator.Result>();
        private readonly List<ComponentRequirementsValidator.Result> _visible = new List<ComponentRequirementsValidator.Result>();
        private ListView _list;
        private ScrollView _details;
        private VisualElement _configuration;
        private Label _summary;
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
            root.Add(ComponentsEditorUI.Header("Asset Requirements", "Check component requirements on assets, prefabs and objects in open scenes."));
            var toolbar = new VisualElement();
            toolbar.AddToClassList("acmp-toolbar");
            var profileField = new ObjectField("Profile")
            {
                objectType = typeof(ComponentRequirementsProfile), allowSceneObjects = false, value = _profile
            };
            profileField.AddToClassList("acmp-search");
            profileField.AddToClassList("acmp-profile-field");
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
            filters.AddToClassList("acmp-toolbar");
            _search = new ToolbarSearchField { tooltip = "Search object name, asset path or scene hierarchy" };
            _search.AddToClassList("acmp-search");
            _onlyProblems = new Toggle("Only problems");
            filters.Add(_search);
            filters.Add(_onlyProblems);
            root.Add(filters);
            _summary = ComponentsEditorUI.Text("", "acmp-requirements-summary");
            root.Add(_summary);
            var body = new VisualElement();
            body.AddToClassList("acmp-requirements-body");
            _list = new ListView(_visible, 58, MakeAssetRow, BindAssetRow) { selectionType = SelectionType.Single };
            _list.AddToClassList("acmp-requirements-assets");
            _list.selectionChanged += selection =>
            {
                _selectedAsset = selection.OfType<ComponentRequirementsValidator.Result>().FirstOrDefault()?.Asset;
                ShowDetails();
            };
            body.Add(_list);
            _details = new ScrollView();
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
            _configuration.Clear();
            if (_profile == null)
            {
                _configuration.Add(new HelpBox("Create or select a profile, choose a ScriptableObject or MonoBehaviour script and add the required components.", HelpBoxMessageType.Info));
                return;
            }
            var foldout = new Foldout { text = "Requirements profile", value = true };
            var scroll = new ScrollView();
            scroll.AddToClassList("acmp-requirements-config");
            scroll.Add(new InspectorElement(_profile));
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
            _summary.text = errors.Count > 0 ? string.Join("\n", errors)
                : $"{_results.Count} objects • {_results.Count(result => result.IsValid)} ready • "
                    + $"{_results.Count(result => !result.IsValid)} with problems • {_visible.Count} shown"
                    + (typeof(MonoBehaviour).IsAssignableFrom(_profile.AssetType)
                        ? "\nScope: prefabs under Assets, open scenes and Prefab Mode. Closed scenes are not scanned." : "")
                    + (_profile.RequiredTypes.Count == 0 ? "\nNo required components configured." : "");
            ShowDetails();
        }

        private static VisualElement MakeAssetRow()
        {
            var row = new VisualElement();
            row.AddToClassList("acmp-requirements-asset");
            row.Add(new Label { name = "assetName" });
            row.Add(new Label { name = "assetStatus" });
            return row;
        }

        private void BindAssetRow(VisualElement row, int index)
        {
            var result = _visible[index];
            row.Q<Label>("assetName").text = result.Asset.name;
            row.Q<Label>("assetStatus").text = result.IsValid ? "Ready"
                : $"Missing: {result.Missing.Count}  •  Errors: {result.Errors.Count}";
            row.tooltip = ComponentRequirementsValidator.GetLocation(result.Asset);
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
                _details.Add(ComponentsEditorUI.Text("No matching object selected.", "acmp-muted"));
                return;
            }
            var result = ComponentRequirementsValidator.Validate(_profile, _selectedAsset);
            var signature = $"{_selectedAsset.GetInstanceID()}:{_selectedAsset.name}:{ComponentRequirementsValidator.GetLocation(_selectedAsset)}:"
                + _profile.ContainerPath + string.Join("|", _profile.RequiredTypes) + string.Join("|", result.Errors);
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
            _details.Add(ComponentsEditorUI.Text(_selectedAsset.name, "acmp-section-title"));
            _details.Add(ComponentsEditorUI.Text(ComponentRequirementsValidator.GetLocation(_selectedAsset), "acmp-muted"));
            _details.Add(ComponentsEditorUI.Button("Select object", () =>
            {
                var selected = _selectedAsset is MonoBehaviour behaviour ? behaviour.gameObject : _selectedAsset;
                Selection.activeObject = selected;
                EditorGUIUtility.PingObject(selected);
            }));
            foreach (var error in result.Errors)
                _details.Add(new HelpBox(error, HelpBoxMessageType.Error));
            if (ComponentRequirementsValidator.ValidateProfile(_profile).Count > 0) return;
            _selectedSerialized = new SerializedObject(_selectedAsset);
            var container = ComponentRequirementsValidator.FindContainer(_selectedSerialized, _profile.ContainerPath);
            if (container == null) return;
            var list = ComponentEditorOperations.List(container);
            var fields = new VisualElement();
            var destinations = new Dictionary<Type, Foldout>();
            for (var i = 0; i < list.arraySize; i++)
            {
                var element = list.GetArrayElementAtIndex(i);
                var type = element.managedReferenceValue?.GetType();
                if (type == null) continue;
                var foldout = new Foldout { text = ObjectNames.NicifyVariableName(type.Name), value = false };
                foldout.Add(new PropertyField(element));
                fields.Add(foldout);
                if (!destinations.ContainsKey(type)) destinations.Add(type, foldout);
            }
            foreach (var name in _profile.RequiredTypes.Distinct())
            {
                var type = ComponentRequirementsProfile.ResolveType(name);
                var missing = result.Missing.Contains(type);
                var row = new VisualElement();
                row.AddToClassList("acmp-toolbar");
                row.Add(ComponentsEditorUI.Text($"{(missing ? "Missing" : "Ready")}: {type.Name}", "acmp-row-title"));
                row.tooltip = type.FullName;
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
                        destination.value = true;
                        destination.Query<Foldout>().ForEach(foldout => foldout.value = true);
                        _details.schedule.Execute(() => _details.ScrollTo(destination));
                    }));
                _details.Add(row);
            }
            _details.Add(ComponentsEditorUI.Text("Component fields", "acmp-section-title"));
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
