using System;
using System.Collections.Generic;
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
        [SerializeField] private string replaceType;
        [SerializeField] private string mode = "New component";
        private readonly List<Type> filteredTypes = new List<Type>();
        private readonly HashSet<Type> addedTypes = new HashSet<Type>();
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

        internal static void ShowReference(SerializedObject serialized, string path, Type type)
        {
            var window = CreateInstance<ComponentPickerWindow>();
            window.owner = serialized.targetObject;
            window.owners = serialized.targetObjects;
            window.propertyPath = path;
            window.replaceType = type.AssemblyQualifiedName;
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
            window.minSize = window.FixedReference ? new Vector2(340, 180) : new Vector2(300, 260);
            var main = EditorGUIUtility.GetMainWindowPosition();
            var height = window.FixedReference ? 190 : 460;
            window.position = new Rect(main.center.x - 200, main.center.y - height / 2f, 400, height);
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
                }
                var source = new ObjectField("Source asset") { objectType = typeof(ComponentsAsset), allowSceneObjects = false, value = sourceAsset };
                source.style.display = mode == "New component" ? DisplayStyle.None : DisplayStyle.Flex;
                source.RegisterValueChangedCallback(evt => { sourceAsset = evt.newValue as ComponentsAsset; ApplyFilter(); });
                if (!FixedReference)
                {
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
                }
                header.Add(source);
            }
            search = new ToolbarSearchField { tooltip = "Search component names and namespaces" };
            search.AddToClassList("acmp-picker-search");
            if (!FixedReference) header.Add(search);
            root.Add(header);

            list = new ListView(filteredTypes, 44, MakeRow, BindRow)
            {
                selectionType = SelectionType.Single
            };
            list.AddToClassList("acmp-picker-list");
            list.selectionChanged += _ => UpdateAddButton();
            list.itemsChosen += _ => AddSelected();
            if (!FixedReference) root.Add(list);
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
            if (!FixedReference) root.schedule.Execute(() => search.Focus());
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
            row.Add(details);
            var added = ComponentsEditorUI.Text("Added", "acmp-badge");
            added.name = "addedBadge";
            row.Add(added);
            return row;
        }

        private void BindRow(VisualElement row, int index)
        {
            var type = filteredTypes[index];
            row.tooltip = type.FullName;
            row.Q<Label>("componentName").text = ObjectNames.NicifyVariableName(type.Name);
            row.Q<Label>("componentNamespace").text = type.Namespace ?? "Global namespace";
            row.Q<Label>("addedBadge").EnableInClassList("acmp-hidden", (!addedTypes.Contains(type) || !string.IsNullOrEmpty(replaceType)));
        }

        private void RefreshTypes()
        {
            if (list == null) return;
            if (owner == null)
            {
                Close();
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
                    var type = Components.ComponentType(components.GetArrayElementAtIndex(i).managedReferenceValue as IComponent);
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

        private void ApplyFilter()
        {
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
            if (selected >= 0 && !FixedReference) list.ScrollToItem(selected);
            empty.text = !requirementsMode && mode != "New component" && sourceAsset == null
                ? "Choose a Components Asset to see its components."
                : ComponentEditorOperations.Types.Count == 0
                ? "No serializable component types found."
                : "No matching components. Try another search.";
            if (FixedReference)
            {
                var type = ComponentRequirementsProfile.ResolveType(replaceType);
                var title = type != null ? ObjectNames.NicifyVariableName(type.Name) : "required";
                empty.text = sourceAsset == null ? $"Choose a Components Asset containing {title}."
                    : $"The selected asset has no local {title} component.";
            }
            empty.EnableInClassList("acmp-hidden", filteredTypes.Count > 0);
            UpdateAddButton();
        }

        private void UpdateAddButton()
        {
            var type = list.selectedItem as Type;
            add.text = requirementsMode ? "Add Requirement" : !string.IsNullOrEmpty(replaceType) ? "Use shared reference" : mode == "Shared reference" ? "Add Reference" : "Add Component";
            add.SetEnabled(type != null && (!addedTypes.Contains(type) || !string.IsNullOrEmpty(replaceType)) && inheritanceError == null);
        }

        private void AddSelected()
        {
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
