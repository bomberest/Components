using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    internal sealed class ComponentPickerWindow : EditorWindow
    {
        [SerializeField] private UnityEngine.Object owner;
        [SerializeField] private UnityEngine.Object[] owners;
        [SerializeField] private string propertyPath;
        [SerializeField] private bool requirementsMode;
        [SerializeField] private ComponentsAsset sourceAsset;
        [SerializeField] private ComponentsAsset currentSource;
        [SerializeField] private string replaceType;
        [SerializeField] private string mode = "New component";
        private readonly List<Type> filteredTypes = new List<Type>();
        // In Choose Shared Source mode the list holds Components Assets and whether each
        // one owns the component, so the window can say has / missing per asset.
        private readonly List<SourceCandidate> filteredSources = new List<SourceCandidate>();
        private readonly List<SourceCandidate> sourceCandidates = new List<SourceCandidate>();
        private readonly HashSet<Type> addedTypes = new HashSet<Type>();
        private Label sourceSummary;
        private Label sourceStatus;

        /// <summary>One Components Asset offered as a shared source.</summary>
        internal sealed class SourceCandidate
        {
            internal readonly ComponentsAsset Asset;
            internal readonly bool HasComponent;
            internal readonly string ValuePreview;
            internal SourceCandidate(ComponentsAsset asset, bool hasComponent, string valuePreview)
            { Asset = asset; HasComponent = hasComponent; ValuePreview = valuePreview; }
        }
        private ToolbarSearchField search;
        private ListView list;
        private Label empty;
        private HelpBox error;
        private Button add;
        private string requirementsSignature;
        private string inheritanceError;
        private bool FixedReference => !string.IsNullOrEmpty(replaceType);

        internal static void Show(SerializedObject serializedObject, string path)
        {
            if (serializedObject.targetObject == null) return;
            serializedObject.ApplyModifiedProperties();
            var window = CreateInstance<ComponentPickerWindow>();
            window.owner = serializedObject.targetObject;
            window.owners = serializedObject.targetObjects;
            window.propertyPath = path;
            ShowPicker(window);
        }

        /// <summary>
        /// Choose Shared Source: lists the Components Assets that own the component
        /// locally, so a source is picked from the assets themselves. <paramref name="current"/>
        /// is the source in use, which the list marks.
        /// </summary>
        internal static void ShowReference(SerializedObject serialized, string path, Type type, ComponentsAsset current = null)
        {
            var window = CreateInstance<ComponentPickerWindow>();
            window.owner = serialized.targetObject;
            window.owners = serialized.targetObjects;
            window.propertyPath = path;
            window.replaceType = type.AssemblyQualifiedName;
            window.currentSource = current;
            window.mode = "Shared reference";
            ShowPicker(window);
        }

        internal static void ShowRequirements(ComponentRequirementsProfile profile)
        {
            if (profile == null) return;
            var window = CreateInstance<ComponentPickerWindow>();
            window.owner = profile;
            window.requirementsMode = true;
            ShowPicker(window);
        }

        private static void ShowPicker(ComponentPickerWindow window)
        {
            window.titleContent = new GUIContent(window.requirementsMode ? "Add Requirement" : window.FixedReference ? "Choose Shared Source" : "Add Component");
            window.minSize = window.FixedReference ? new Vector2(420, 300) : new Vector2(300, 260);
            var main = EditorGUIUtility.GetMainWindowPosition();
            var height = window.FixedReference ? 380 : 460;
            window.position = new Rect(main.center.x - 210, main.center.y - height / 2f, 420, height);
            window.ShowUtility();
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed += RefreshTypes;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= RefreshTypes;
        }

        private void OnFocus()
        {
            RefreshTypes();
        }

        public void CreateGUI()
        {
            requirementsSignature = null;
            var root = rootVisualElement;
            root.Clear();
            ComponentsEditorUI.ApplyTheme(root);
            root.AddToClassList("acmp-picker");
            var header = new VisualElement();
            header.AddToClassList("acmp-picker-header");
            var targetName = ComponentsEditorUI.Text(owners?.Length > 1 ? $"{owners.Length} selected objects"
                : owner != null ? owner.name : "Object unavailable", "acmp-muted");
            targetName.tooltip = requirementsMode ? "Required types will be added to this profile"
                : FixedReference ? "Changes the shared source for this component on the selected objects"
                : "Adds to selected objects where this component is absent";
            header.Add(targetName);
            if (!requirementsMode)
            {
                if (FixedReference)
                {
                    var type = ComponentRequirementsProfile.ResolveType(replaceType);
                    header.Add(ComponentsEditorUI.Text(type != null ? ObjectNames.NicifyVariableName(type.Name) : "Component unavailable", "acmp-picker-name"));
                    sourceSummary = ComponentsEditorUI.Text("", "acmp-muted");
                    header.Add(sourceSummary);
                    sourceStatus = ComponentsEditorUI.Text("", "acmp-warn-text");
                    sourceStatus.name = "sourceStatus";
                    sourceStatus.EnableInClassList("acmp-hidden", true);
                    header.Add(sourceStatus);
                }
                else
                {
                    var source = new ObjectField("Source asset") { objectType = typeof(ComponentsAsset), allowSceneObjects = false, value = sourceAsset };
                    source.style.display = mode == "New component" ? DisplayStyle.None : DisplayStyle.Flex;
                    source.RegisterValueChangedCallback(evt => { sourceAsset = evt.newValue as ComponentsAsset; ApplyFilter(); });
                    var modeField = new PopupField<string>("Mode", new List<string> { "New component", "Copy from asset", "Shared reference" }, mode);
                    header.Add(modeField);
                    var defaults = new ObjectField("Project defaults") { objectType = typeof(ComponentsAsset), allowSceneObjects = false, value = ComponentDefaults.instance.Preset };
                    defaults.tooltip = "Copies initial values when adding a new component. Missing types use their constructor defaults.";
                    defaults.style.display = mode == "New component" ? DisplayStyle.Flex : DisplayStyle.None;
                    defaults.RegisterValueChangedCallback(evt => ComponentDefaults.instance.SetPreset(evt.newValue as ComponentsAsset));
                    header.Add(defaults);
                    modeField.RegisterValueChangedCallback(evt =>
                    {
                        mode = evt.newValue;
                        defaults.style.display = mode == "New component" ? DisplayStyle.Flex : DisplayStyle.None;
                        source.style.display = mode == "New component" ? DisplayStyle.None : DisplayStyle.Flex;
                        ApplyFilter();
                    });
                    header.Add(source);
                }
            }
            search = new ToolbarSearchField
            {
                tooltip = FixedReference ? "Search Components Assets by name or path" : "Search component names and namespaces"
            };
            search.AddToClassList("acmp-picker-search");
            header.Add(search);
            root.Add(header);

            list = new ListView(FixedReference ? (System.Collections.IList)filteredSources : filteredTypes, FixedReference ? 62 : 44, MakeRow, BindRow)
            {
                selectionType = SelectionType.Single
            };
            list.AddToClassList("acmp-picker-list");
            list.selectionChanged += _ => UpdateAddButton();
            list.itemsChosen += _ => AddSelected();
            root.Add(list);
            empty = ComponentsEditorUI.Text("", "acmp-picker-empty");
            root.Add(empty);
            error = new HelpBox("", HelpBoxMessageType.Error);
            error.AddToClassList("acmp-hidden");
            root.Add(error);

            var actions = new VisualElement();
            actions.AddToClassList("acmp-picker-actions");
            actions.Add(ComponentsEditorUI.Button("Cancel", Close));
            add = ComponentsEditorUI.Button(requirementsMode ? "Add Requirement" : "Add Component", AddSelected, true);
            actions.Add(add);
            root.Add(actions);
            search.RegisterValueChangedCallback(_ => ApplyFilter());
            root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Escape)
                    Close();
                else if ((evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                    && (search.Contains(evt.target as VisualElement) || list.Contains(evt.target as VisualElement)
                        || evt.target == list))
                    AddSelected();
                else if (evt.keyCode == KeyCode.DownArrow && search.Contains(evt.target as VisualElement))
                    list.Focus();
                else
                    return;
                evt.StopPropagation();
                evt.PreventDefault();
            }, TrickleDown.TrickleDown);
            RefreshTypes();
            root.schedule.Execute(() => search.Focus());
            if (requirementsMode) root.schedule.Execute(RefreshTypes).Every(300);
        }

        private static VisualElement MakeRow()
        {
            var row = new VisualElement();
            row.AddToClassList("acmp-picker-row");
            var details = new VisualElement();
            details.AddToClassList("acmp-picker-details");
            var name = ComponentsEditorUI.Text("", "acmp-picker-name");
            name.name = "componentName";
            details.Add(name);
            var typeNamespace = ComponentsEditorUI.Text("", "acmp-picker-namespace");
            typeNamespace.name = "componentNamespace";
            details.Add(typeNamespace);
            var value = ComponentsEditorUI.Text("", "acmp-picker-value");
            value.name = "componentValue";
            value.AddToClassList("acmp-hidden");
            details.Add(value);
            row.Add(details);
            var current = ComponentsEditorUI.Text("Current", "acmp-badge");
            current.name = "currentBadge";
            row.Add(current);
            var added = ComponentsEditorUI.Text("Added", "acmp-badge");
            added.name = "addedBadge";
            row.Add(added);
            return row;
        }

        private void BindRow(VisualElement row, int index)
        {
            if (FixedReference)
            {
                row.AddToClassList("acmp-picker-source-row");
                var candidate = filteredSources[index];
                var asset = candidate.Asset;
                // The badge uses the plain type name so it stays short in the row.
                var title = ComponentRequirementsProfile.ResolveType(replaceType)?.Name ?? "component";
                var path = AssetDatabase.GetAssetPath(asset);
                row.tooltip = candidate.HasComponent
                    ? $"{path}\nOwns a local {title} component.\n{candidate.ValuePreview.Replace(" · ", "\n")}"
                    : $"{path}\nNo local {title} component, so it cannot be used as a shared source.";
                row.Q<Label>("componentName").text = asset.name;
                row.Q<Label>("componentNamespace").text = path;
                var value = row.Q<Label>("componentValue");
                value.text = candidate.HasComponent ? candidate.ValuePreview : "—";
                value.tooltip = candidate.ValuePreview.Replace(" · ", "\n");
                value.RemoveFromClassList("acmp-hidden");
                var current = row.Q<Label>("currentBadge");
                current.EnableInClassList("acmp-hidden", asset != currentSource);
                var presence = row.Q<Label>("addedBadge");
                presence.text = (candidate.HasComponent ? "Has " : "Missing ") + title;
                presence.EnableInClassList("acmp-badge-warn", !candidate.HasComponent);
                presence.EnableInClassList("acmp-hidden", false);
                return;
            }
            var type = filteredTypes[index];
            row.RemoveFromClassList("acmp-picker-source-row");
            row.Q<Label>("componentValue").AddToClassList("acmp-hidden");
            row.tooltip = type.FullName;
            row.Q<Label>("componentName").text = ObjectNames.NicifyVariableName(type.Name);
            row.Q<Label>("componentNamespace").text = type.Namespace ?? "Global namespace";
            row.Q<Label>("currentBadge").EnableInClassList("acmp-hidden", true);
            var added = row.Q<Label>("addedBadge");
            added.text = "Added";
            added.RemoveFromClassList("acmp-badge-warn");
            added.EnableInClassList("acmp-hidden", !addedTypes.Contains(type) || !string.IsNullOrEmpty(replaceType));
        }

        private void RefreshTypes()
        {
            if (list == null) return;
            if (owner == null)
            {
                Close();
                return;
            }
            if (FixedReference)
            {
                RefreshSourceCandidates();
                ApplyFilter();
                return;
            }
            using (var serializedObject = new SerializedObject(owner))
            {
                if (requirementsMode)
                {
                    var resolved = ((ComponentRequirementsProfile)owner).GetRequirements(out inheritanceError);
                    var signature = string.Join("|", resolved.Select(item => item.TypeName)) + ";" + inheritanceError;
                    if (signature == requirementsSignature) return;
                    requirementsSignature = signature;
                    addedTypes.Clear();
                    error.text = inheritanceError ?? "";
                    error.EnableInClassList("acmp-hidden", inheritanceError == null);
                    foreach (var requirement in resolved)
                    {
                        var type = ComponentRequirementsProfile.ResolveType(requirement.TypeName);
                        if (type != null) addedTypes.Add(type);
                    }
                    ApplyFilter();
                    return;
                }
                addedTypes.Clear();
                var property = serializedObject.FindProperty(propertyPath);
                if (property == null)
                {
                    Close();
                    return;
                }
                var components = ComponentEditorOperations.List(property);
                for (var i = 0; i < components.arraySize; i++)
                {
                    var type = ComponentsContainer.ComponentType(components.GetArrayElementAtIndex(i).managedReferenceValue as IComponent);
                    if (type != null) addedTypes.Add(type);
                }
                if (owners != null)
                    foreach (var target in owners.Where(target => target != null && target != owner))
                        using (var other = new SerializedObject(target))
                        {
                            var container = other.FindProperty(propertyPath);
                            if (container == null) continue;
                            addedTypes.RemoveWhere(type => !ComponentEditorOperations.Contains(ComponentEditorOperations.List(container), type));
                        }
            }
            ApplyFilter();
        }

        /// <summary>
        /// Collects every Components Asset under Assets and records whether it owns the
        /// component locally, which is what the list reports per row.
        /// </summary>
        private void RefreshSourceCandidates()
        {
            sourceCandidates.Clear();
            var type = ComponentRequirementsProfile.ResolveType(replaceType);
            if (type == null) return;
            foreach (var guid in AssetDatabase.FindAssets("t:ComponentsAsset", new[] { "Assets" }))
            {
                var asset = AssetDatabase.LoadAssetAtPath<ComponentsAsset>(AssetDatabase.GUIDToAssetPath(guid));
                // The objects being edited cannot reference their own asset.
                if (asset == null || (owners != null && owners.Contains(asset)) || owner == asset) continue;
                var hasComponent = asset.Container.FindLocal(type) != null;
                sourceCandidates.Add(new SourceCandidate(asset, hasComponent, hasComponent ? SourceValuePreview(asset, type) : ""));
            }
            sourceCandidates.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Asset.name, right.Asset.name));
        }

        private static string SourceValuePreview(ComponentsAsset asset, Type type)
        {
            var values = new List<string>();
            using (var serialized = new SerializedObject(asset))
            {
                var component = ComponentEditorOperations.Find(serialized.FindProperty("_components"), type);
                if (component == null) return "No serialized fields";
                var end = component.GetEndProperty();
                var cursor = component.Copy();
                var enter = true;
                while (cursor.NextVisible(enter) && !SerializedProperty.EqualContents(cursor, end))
                {
                    enter = (cursor.propertyType == SerializedPropertyType.Generic || cursor.propertyType == SerializedPropertyType.ManagedReference)
                        && !cursor.isArray && cursor.hasVisibleChildren;
                    if (enter) continue;
                    var path = cursor.propertyPath.Substring(component.propertyPath.Length + 1);
                    var title = string.Join(".", path.Split('.').Select(ObjectNames.NicifyVariableName));
                    values.Add(title + ": " + SourceFieldValue(cursor));
                }
            }
            return values.Count > 0 ? string.Join(" · ", values) : "No serialized fields";
        }

        private static string SourceFieldValue(SerializedProperty property)
        {
            if (property.isArray && property.propertyType != SerializedPropertyType.String) return property.arraySize + " items";
            switch (property.propertyType)
            {
                case SerializedPropertyType.ObjectReference: return property.objectReferenceValue != null ? property.objectReferenceValue.name : "None";
                case SerializedPropertyType.ExposedReference: return property.exposedReferenceValue != null ? property.exposedReferenceValue.name : "None";
                case SerializedPropertyType.LayerMask: return property.intValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Enum:
                    return property.enumValueIndex >= 0 && property.enumValueIndex < property.enumDisplayNames.Length
                        ? property.enumDisplayNames[property.enumValueIndex] : property.intValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.String: return "\"" + property.stringValue.Replace("\r", "").Replace("\n", " ↵ ") + "\"";
                case SerializedPropertyType.Color: return "#" + ColorUtility.ToHtmlStringRGBA(property.colorValue);
                case SerializedPropertyType.Vector2: return property.vector2Value.ToString("G4");
                case SerializedPropertyType.Vector3: return property.vector3Value.ToString("G4");
                case SerializedPropertyType.Vector4: return property.vector4Value.ToString("G4");
                case SerializedPropertyType.Quaternion: return property.quaternionValue.ToString("G4");
                case SerializedPropertyType.ManagedReference: return property.managedReferenceValue == null ? "None" : ObjectNames.NicifyVariableName(property.managedReferenceValue.GetType().Name);
                case SerializedPropertyType.Generic: return "—";
                case SerializedPropertyType.AnimationCurve: return property.animationCurveValue.length + " keys";
                case SerializedPropertyType.Gradient: return "Gradient";
                default: return Convert.ToString(property.boxedValue, CultureInfo.InvariantCulture) ?? "—";
            }
        }

        private void ApplyFilter()
        {
            if (FixedReference)
            {
                ApplySourceFilter();
                return;
            }
            var previous = list.selectedItem as Type;
            var query = (search.value ?? "").Trim();
            filteredTypes.Clear();
            foreach (var type in ComponentEditorOperations.Types)
            {
                if (!requirementsMode && mode != "New component" && (sourceAsset == null || sourceAsset.Container.FindLocal(type) == null)) continue;
                if (!string.IsNullOrEmpty(replaceType) && type.AssemblyQualifiedName != replaceType) continue;
                if (query.Length == 0
                    || (type.FullName ?? type.Name).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                    || ObjectNames.NicifyVariableName(type.Name).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    filteredTypes.Add(type);
            }
            list.RefreshItems();
            var selected = previous == null ? -1 : filteredTypes.IndexOf(previous);
            if (selected < 0) selected = filteredTypes.FindIndex(type => (!addedTypes.Contains(type) || !string.IsNullOrEmpty(replaceType)));
            list.selectedIndex = selected;
            if (selected >= 0) list.ScrollToItem(selected);
            empty.text = !requirementsMode && mode != "New component" && sourceAsset == null
                ? "Choose a Components Asset to see its components."
                : ComponentEditorOperations.Types.Count == 0
                ? "No serializable component types found."
                : "No matching components. Try another search.";
            empty.EnableInClassList("acmp-hidden", filteredTypes.Count > 0);
            UpdateAddButton();
        }

        /// <summary>
        /// Lists the Components Assets, assets that own the component first, and keeps
        /// the current source selected. Assets without the component stay visible but
        /// are marked and cannot be applied.
        /// </summary>
        private void ApplySourceFilter()
        {
            var previous = (list.selectedItem as SourceCandidate)?.Asset;
            var query = (search.value ?? "").Trim();
            filteredSources.Clear();
            foreach (var candidate in sourceCandidates)
            {
                var path = AssetDatabase.GetAssetPath(candidate.Asset);
                if (query.Length > 0 && (candidate.Asset.name + " " + path).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                filteredSources.Add(candidate);
            }
            filteredSources.Sort((left, right) => left.HasComponent != right.HasComponent
                ? (left.HasComponent ? -1 : 1)
                : StringComparer.OrdinalIgnoreCase.Compare(left.Asset.name, right.Asset.name));
            list.RefreshItems();
            var selected = previous == null ? -1 : filteredSources.FindIndex(candidate => candidate.Asset == previous);
            if (selected < 0 && currentSource != null) selected = filteredSources.FindIndex(candidate => candidate.Asset == currentSource);
            if (selected < 0) selected = filteredSources.FindIndex(candidate => candidate.HasComponent);
            list.selectedIndex = selected;
            if (selected >= 0) list.ScrollToItem(selected);
            var type = ComponentRequirementsProfile.ResolveType(replaceType);
            var owners = sourceCandidates.Count(candidate => candidate.HasComponent);
            if (sourceSummary != null)
                sourceSummary.text = type == null ? "The component type of this reference is unavailable."
                    : $"{owners} of {sourceCandidates.Count} Components Assets own {ObjectNames.NicifyVariableName(type.Name)} locally";
            empty.text = sourceCandidates.Count == 0 ? "No Components Assets were found under Assets." : "";
            empty.EnableInClassList("acmp-hidden", sourceCandidates.Count > 0);
            UpdateAddButton();
        }

        /// <summary>Explains why a listed asset cannot be used, or clears the notice.</summary>
        private void UpdateSourceStatus(SourceCandidate candidate)
        {
            if (sourceStatus == null) return;
            var type = ComponentRequirementsProfile.ResolveType(replaceType);
            var title = ObjectNames.NicifyVariableName(type?.Name ?? "component");
            sourceStatus.text = candidate != null && !candidate.HasComponent
                ? $"{candidate.Asset.name} has no local {title} component, so it cannot be a shared source."
                : "";
            sourceStatus.EnableInClassList("acmp-hidden", sourceStatus.text.Length == 0);
        }

        private void UpdateAddButton()
        {
            add.text = requirementsMode ? "Add Requirement" : FixedReference ? "Use shared reference" : mode == "Shared reference" ? "Add Reference" : "Add Component";
            if (FixedReference)
            {
                var candidate = list.selectedItem as SourceCandidate;
                add.SetEnabled(candidate != null && candidate.HasComponent);
                UpdateSourceStatus(candidate);
                return;
            }
            var type = list.selectedItem as Type;
            add.SetEnabled(type != null && (!addedTypes.Contains(type) || !string.IsNullOrEmpty(replaceType)) && inheritanceError == null);
        }

        /// <summary>Replaces the shared source with the selected asset, keeping the values linked.</summary>
        private void UseSelectedSource()
        {
            if (!(list.selectedItem is SourceCandidate candidate) || !candidate.HasComponent || owner == null) return;
            var asset = candidate.Asset;
            var type = ComponentRequirementsProfile.ResolveType(replaceType);
            if (type == null) return;
            try
            {
                ComponentEditorOperations.FromAsset(owners ?? new[] { owner }, propertyPath, type, asset, true, true);
                Close();
            }
            catch (Exception exception)
            {
                error.text = exception.Message;
                error.RemoveFromClassList("acmp-hidden");
                if (!(exception is InvalidOperationException)) Debug.LogException(exception);
            }
        }

        private void AddSelected()
        {
            if (FixedReference)
            {
                UseSelectedSource();
                return;
            }
            var type = list.selectedItem as Type;
            if (type == null || (addedTypes.Contains(type) && string.IsNullOrEmpty(replaceType)) || owner == null) return;
            try
            {
                using (var serializedObject = new SerializedObject(owner))
                {
                    if (requirementsMode)
                    {
                        var resolved = ((ComponentRequirementsProfile)owner).GetRequirements(out var chainError);
                        if (chainError != null || resolved.Any(item => ComponentRequirementsProfile.ResolveType(item.TypeName) == type))
                        {
                            RefreshTypes();
                            return;
                        }
                        var types = serializedObject.FindProperty("_requiredTypes");
                        for (var i = 0; i < types.arraySize; i++)
                            if (ComponentRequirementsProfile.ResolveType(types.GetArrayElementAtIndex(i).stringValue) == type)
                            {
                                RefreshTypes();
                                return;
                            }
                        types.InsertArrayElementAtIndex(types.arraySize);
                        types.GetArrayElementAtIndex(types.arraySize - 1).stringValue = type.AssemblyQualifiedName;
                        serializedObject.ApplyModifiedProperties();
                        Close();
                        return;
                    }
                    var property = serializedObject.FindProperty(propertyPath);
                    if (property == null) return;
                    if (mode != "New component")
                    {
                        ComponentEditorOperations.FromAsset(owners ?? new[] { owner }, propertyPath, type, sourceAsset,
                            mode == "Shared reference", !string.IsNullOrEmpty(replaceType));
                        Close();
                        return;
                    }
                    if (owners?.Length > 1)
                    {
                        ComponentEditorOperations.Add(owners, propertyPath, type);
                        Close();
                        return;
                    }
                    if (ComponentEditorOperations.Contains(ComponentEditorOperations.List(property), type))
                    {
                        RefreshTypes();
                        return;
                    }
                    ComponentEditorOperations.Add(property, type);
                }
                Close();
            }
            catch (Exception exception)
            {
                error.text = exception.Message;
                error.RemoveFromClassList("acmp-hidden");
                if (!(exception is InvalidOperationException)) Debug.LogException(exception);
            }
        }
    }
}
