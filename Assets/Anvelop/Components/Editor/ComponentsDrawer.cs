using System;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Container = Anvelop.Components.Components;

namespace Anvelop.Components.Editor
{
    [CustomPropertyDrawer(typeof(Container))]
    public sealed class ComponentsDrawer : PropertyDrawer
    {
        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            if (property.serializedObject.isEditingMultipleObjects)
                return ComponentsMultiEditor.CreateGUI(property);
            var root = new VisualElement();
            ComponentsEditorUI.ApplyTheme(root);
            root.AddToClassList("acmp-inspector");
            var serializedObject = property.serializedObject;
            var path = property.propertyPath;
            var displayName = property.displayName;
            var foldout = new Foldout { text = displayName, value = property.isExpanded };
            foldout.AddToClassList("acmp-container");
            foldout.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != foldout || serializedObject.targetObject == null) return;
                var current = serializedObject.FindProperty(path);
                if (current != null) current.isExpanded = evt.newValue;
            });
            root.Add(foldout);
            foldout.tooltip = "Right-click a component to copy it. Right-click the Components header to paste a whole component.";
            ComponentClipboardActions.Attach(foldout, serializedObject.targetObjects, path, root);
            var section = ComponentsEditorUI.Section();
            section.AddToClassList("acmp-inspector-body");
            foldout.Add(section);

            var requirementsWarning = new HelpBox("", HelpBoxMessageType.Error) { name = "requirementsWarning" };
            requirementsWarning.AddToClassList("acmp-hidden");
            section.Add(requirementsWarning);

            var toolbar = new VisualElement();
            toolbar.AddToClassList("acmp-toolbar");
            var search = new ToolbarSearchField { tooltip = "Search component names, namespaces and groups" };
            search.AddToClassList("acmp-search");
            var filter = new PopupField<string>(new List<string> { "All", "Ready", "Missing" }, 0)
            {
                tooltip = "Filter by component status"
            };
            filter.AddToClassList("acmp-filter");
            toolbar.Add(search);
            toolbar.Add(filter);
            toolbar.AddToClassList("acmp-hidden");
            section.Add(toolbar);

            var actions = new VisualElement();
            actions.AddToClassList("acmp-header-actions");
            var filtersVisible = false;
            var filtersButton = ComponentsEditorUI.Button("Filter", () =>
            {
                filtersVisible = !filtersVisible;
                toolbar.EnableInClassList("acmp-hidden", !filtersVisible);
                if (filtersVisible)
                {
                    foldout.value = true;
                    search.Focus();
                }
                else
                {
                    search.value = "";
                    filter.value = "All";
                }
            });
            filtersButton.tooltip = "Show or hide search and status filter";
            filtersButton.AddToClassList("acmp-header-button");
            actions.Add(filtersButton);
            if (serializedObject.targetObject is ScriptableObject || serializedObject.targetObject is MonoBehaviour)
            {
                root.AddToClassList("acmp-has-requirement");
                var requirement = ComponentsEditorUI.Button("Requirement", () =>
                    ComponentRequirementsNavigation.OpenRequirements(serializedObject.targetObjects, path));
                requirement.name = "openRequirements";
                requirement.tooltip = "Open Validation on the Requirements tab for this type and container";
                requirement.AddToClassList("acmp-header-button");
                actions.Add(requirement);
                var validation = ComponentsEditorUI.Button("Validation", () =>
                    ComponentRequirementsNavigation.OpenValidation(serializedObject.targetObjects, path));
                validation.name = "openValidation";
                validation.tooltip = "Validate this type and edit matching objects";
                validation.AddToClassList("acmp-header-button");
                actions.Add(validation);
            }
            ComponentsEditorUI.AddTableButton(actions, serializedObject, path);
            var add = ComponentsEditorUI.Button("+ Add", () =>
            {
                foldout.value = true;
                ShowMenu(serializedObject, path);
            }, true);
            add.tooltip = "Add Component";
            add.AddToClassList("acmp-header-button");
            actions.Add(add);
            foldout.Insert(0, actions);

            var rows = new VisualElement();
            rows.AddToClassList("acmp-list");
            section.Add(rows);
            var empty = new VisualElement();
            empty.AddToClassList("acmp-empty");
            var emptyTitle = ComponentsEditorUI.Text("", "acmp-empty-title");
            empty.Add(emptyTitle);
            var clear = ComponentsEditorUI.Button("Clear filters", () =>
            {
                search.value = "";
                filter.value = "All";
            });
            empty.Add(clear);
            section.Add(empty);

            var entries = new List<(VisualElement row, string name, bool missing, VisualElement group)>();
            var groups = new List<VisualElement>();
            string lastSignature = null;
            var pending = false;

            void ApplyFilter()
            {
                var query = (search.value ?? "").Trim();
                var visible = 0;
                var visibleGroups = new HashSet<VisualElement>();
                foreach (var entry in entries)
                {
                    var matches = (query.Length == 0 || entry.name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                        && (filter.value == "All" || (filter.value == "Missing") == entry.missing);
                    entry.row.EnableInClassList("acmp-hidden", !matches);
                    if (matches)
                    {
                        visible++;
                        visibleGroups.Add(entry.group);
                    }
                }
                foreach (var group in groups)
                {
                    group.EnableInClassList("acmp-hidden", !visibleGroups.Contains(group));
                    if (group is Foldout groupFoldout)
                        groupFoldout.SetValueWithoutNotify(query.Length > 0 || filter.value != "All"
                            || SessionState.GetBool((string)group.userData, true));
                    else
                        group.EnableInClassList("acmp-ungrouped-separated", visibleGroups.Contains(group) && visibleGroups.Count > 1);
                }
                empty.EnableInClassList("acmp-hidden", visible != 0);
                var isEmpty = entries.Count == 0;
                emptyTitle.text = isEmpty ? "No components yet" : "No matching components";
                clear.EnableInClassList("acmp-hidden", isEmpty);
            }

            void Refresh()
            {
                pending = false;
                if (serializedObject.targetObject == null) return;
                serializedObject.UpdateIfRequiredOrScript();
                var current = serializedObject.FindProperty(path);
                if (current == null) return;
                var list = ComponentEditorOperations.List(current);
                if (ComponentEditorOperations.Sort(list))
                    serializedObject.ApplyModifiedProperties();

                var requirements = GetRequirementsStatus(serializedObject.targetObject, path);
                requirementsWarning.text = requirements.message;
                requirementsWarning.messageType = requirements.hasErrors ? HelpBoxMessageType.Error : HelpBoxMessageType.Warning;
                requirementsWarning.EnableInClassList("acmp-hidden", string.IsNullOrEmpty(requirements.message));
                foldout.text = $"{displayName} ({list.arraySize})" + RequirementsSuffix(requirements);

                var signature = new StringBuilder();
                foreach (var type in requirements.missing)
                    signature.Append("required:").Append(type.AssemblyQualifiedName).Append(';');
                signature.Append(ComponentRequirementsValidator.CanEdit(serializedObject.targetObject));
                for (var i = 0; i < list.arraySize; i++)
                {
                    var element = list.GetArrayElementAtIndex(i);
                    var groupKey = GroupKey(element.managedReferenceValue as IComponent);
                    signature.Append(element.managedReferenceId).Append(':')
                        .Append(element.managedReferenceFullTypename).Append(':')
                        .Append(groupKey.Length).Append(':').Append(groupKey).Append(';');
                }
                if (lastSignature == signature.ToString()) return;
                lastSignature = signature.ToString();
                rows.Unbind();
                rows.Clear();
                entries.Clear();
                groups.Clear();
                string previousGroup = null;
                VisualElement category = null;

                if (requirements.missing.Count > 0)
                {
                    var missingGroup = new VisualElement { name = "missingRequirements" };
                    rows.Add(missingGroup);
                    groups.Add(missingGroup);
                    foreach (var type in requirements.missing)
                    {
                        var title = ObjectNames.NicifyVariableName(type.Name);
                        var row = new VisualElement { tooltip = type.FullName, userData = type };
                        row.AddToClassList("acmp-required-missing-row");
                        row.Add(ComponentsEditorUI.Text(title, "acmp-row-title"));
                        row.Add(ComponentsEditorUI.Text("Missing", "acmp-badge"));
                        var addRequired = ComponentsEditorUI.Button("Add", () =>
                        {
                            var error = AddRequired(serializedObject, path, type);
                            if (error != null)
                            {
                                requirementsWarning.text = error;
                                requirementsWarning.messageType = HelpBoxMessageType.Error;
                                requirementsWarning.RemoveFromClassList("acmp-hidden");
                            }
                            else QueueRefresh();
                        });
                        addRequired.SetEnabled(CanAddRequired(serializedObject.targetObject, type));
                        addRequired.tooltip = addRequired.enabledSelf ? "Add this required component. Supports Undo."
                            : "Cannot add: the object is read-only or the type has no supported default constructor.";
                        row.Add(addRequired);
                        missingGroup.Add(row);
                        entries.Add((row, title + " " + type.FullName, true, missingGroup));
                    }
                }

                for (var i = 0; i < list.arraySize; i++)
                {
                    var index = i;
                    var element = list.GetArrayElementAtIndex(i);
                    var referenceId = element.managedReferenceId;
                    var component = element.managedReferenceValue as IComponent;
                    var type = Container.ComponentType(component);
                    var groupKey = GroupKey(component);
                    if (!StringComparer.OrdinalIgnoreCase.Equals(previousGroup, groupKey))
                    {
                        if (Container.GetGroup(component).Length == 0)
                        {
                            category = new VisualElement();
                            category.AddToClassList("acmp-ungrouped");
                        }
                        else
                        {
                            var stateKey = GroupStateKey(serializedObject, path, groupKey);
                            var groupFoldout = new Foldout
                            {
                                text = GroupTitle(component),
                                tooltip = GroupTitle(component),
                                value = SessionState.GetBool(stateKey, true),
                                userData = stateKey
                            };
                            groupFoldout.AddToClassList("acmp-group");
                            groupFoldout.RegisterValueChangedCallback(evt =>
                            {
                                if (evt.target == groupFoldout)
                                    SessionState.SetBool(stateKey, evt.newValue);
                            });
                            category = groupFoldout;
                        }
                        groups.Add(category);
                        rows.Add(category);
                        previousGroup = groupKey;
                    }
                    var title = type == null ? "Missing component" : ObjectNames.NicifyVariableName(type.Name);
                    var tooltip = type?.FullName ?? "Restore the component script or remove this entry.";
                    var group = new VisualElement();
                    group.AddToClassList("acmp-row");
                    if (type != null)
                    {
                        ComponentsEditorUI.AddComponentMenu(group, type);
                        ComponentsEditorUI.AddSharingMenu(group, serializedObject, path, type);
                        ComponentClipboardActions.Attach(group, serializedObject.targetObjects, path, root, type);
                    }
                    var remove = ComponentsEditorUI.Button("−", () =>
                    {
                        if (serializedObject.targetObject == null) return;
                        serializedObject.UpdateIfRequiredOrScript();
                        var container = serializedObject.FindProperty(path);
                        if (container == null) return;
                        var currentList = ComponentEditorOperations.List(container);
                        // A delayed UI refresh must never remove a different component.
                        if (index >= currentList.arraySize || currentList.GetArrayElementAtIndex(index).managedReferenceId != referenceId)
                        {
                            QueueRefresh();
                            return;
                        }
                        if (!ComponentEditorOperations.ConfirmRemoval(title, serializedObject.targetObject)) return;
                        currentList.DeleteArrayElementAtIndex(index);
                        serializedObject.ApplyModifiedProperties();
                        QueueRefresh();
                    });
                    remove.tooltip = $"Remove {title}";
                    remove.AddToClassList("acmp-remove");
                    var fields = new VisualElement();
                    fields.AddToClassList("acmp-fields");
                    if (type == null)
                    {
                        var header = new VisualElement { tooltip = tooltip };
                        header.AddToClassList("acmp-row-header");
                        header.Add(ComponentsEditorUI.Text(title, "acmp-row-title"));
                        header.Add(ComponentsEditorUI.Text("Missing", "acmp-badge"));
                        group.Add(header);
                        fields.Add(new HelpBox("Missing component type. Restore its script or remove this entry.", HelpBoxMessageType.Warning));
                    }
                    else
                    {
                        var field = new PropertyField(element, title) { tooltip = tooltip };
                        field.AddToClassList("acmp-component-field");
                        fields.Add(field);
                    }
                    group.Add(fields);
                    group.Add(remove);
                    category.Add(group);
                    entries.Add((group, title + " " + type?.FullName + " " + Container.GetGroup(component), type == null, category));
                }
                rows.Bind(serializedObject);
                ApplyFilter();
            }

            void QueueRefresh()
            {
                if (pending) return;
                pending = true;
                root.schedule.Execute(Refresh);
            }

            void OnProfileChanged(ref ObjectChangeEventStream stream)
            {
                for (var i = 0; i < stream.length; i++)
                {
                    if (stream.GetEventType(i) != ObjectChangeKind.ChangeAssetObjectProperties) continue;
                    stream.GetChangeAssetObjectPropertiesEvent(i, out var change);
                    if (EditorUtility.InstanceIDToObject(change.instanceId) is ComponentRequirementsProfile)
                    {
                        QueueRefresh();
                        return;
                    }
                }
            }

            search.RegisterValueChangedCallback(_ => ApplyFilter());
            filter.RegisterValueChangedCallback(_ => ApplyFilter());
            root.TrackSerializedObjectValue(serializedObject, _ => QueueRefresh());
            root.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                EditorApplication.projectChanged += QueueRefresh;
                ComponentOrderSettings.Changed += QueueRefresh;
                Undo.undoRedoPerformed += QueueRefresh;
                ObjectChangeEvents.changesPublished += OnProfileChanged;
                ComponentsEditorUI.ApplyTheme(root);
                QueueRefresh();
            });
            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                EditorApplication.projectChanged -= QueueRefresh;
                ComponentOrderSettings.Changed -= QueueRefresh;
                Undo.undoRedoPerformed -= QueueRefresh;
                ObjectChangeEvents.changesPublished -= OnProfileChanged;
            });
            return root;
        }

        internal static (string message, List<Type> missing, bool hasErrors) GetRequirementsStatus(UnityEngine.Object owner, string path)
        {
            if (owner == null || !ComponentRequirementsValidator.IsSupportedOwner(owner.GetType())) return ("", new List<Type>(), false);
            var messages = new List<string>();
            var missing = new HashSet<Type>();
            var hasErrors = false;
            foreach (var profile in ComponentRequirementsNavigation.FindProfiles(owner.GetType(), path))
            {
                var result = ComponentRequirementsValidator.Validate(profile, owner);
                if (result.Missing.Count > 0)
                {
                    foreach (var type in result.Missing)
                        missing.Add(type);
                }
                foreach (var error in result.Errors)
                {
                    hasErrors = true;
                    messages.Add($"{profile.name}: {error}");
                }
            }
            return (string.Join("\n", messages), missing.OrderBy(type => type.FullName, StringComparer.OrdinalIgnoreCase).ToList(), hasErrors);
        }

        private static string RequirementsSuffix((string message, List<Type> missing, bool hasErrors) status) =>
            (status.missing.Count > 0 ? $" — Missing {status.missing.Count}" : "") + (status.hasErrors ? " — Requirements error" : "");

        private static bool CanAddRequired(UnityEngine.Object owner, Type type) =>
            ComponentRequirementsValidator.CanEdit(owner) && ComponentEditorOperations.Types.Contains(type);

        private static string AddRequired(SerializedObject serializedObject, string path, Type type)
        {
            if (serializedObject.targetObject == null || !CanAddRequired(serializedObject.targetObject, type)) return null;
            try
            {
                serializedObject.UpdateIfRequiredOrScript();
                var current = ComponentRequirementsValidator.FindContainer(serializedObject, path);
                if (current == null || !GetRequirementsStatus(serializedObject.targetObject, path).missing.Contains(type)) return null;
                Undo.SetCurrentGroupName($"Add required {type.Name}");
                ComponentEditorOperations.Add(current, type);
                return null;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return $"Could not add {type.Name}: {exception.GetBaseException().Message}";
            }
        }

        private static float RequirementsHeight(string message) => string.IsNullOrEmpty(message) ? 0
            : Mathf.Max(38, EditorStyles.helpBox.CalcHeight(new GUIContent(message), Mathf.Max(100, EditorGUIUtility.currentViewWidth - 60))) + 4;

        private static string GroupKey(IComponent component) => "group:" + Container.GetGroup(component);

        private static string GroupTitle(IComponent component) => Container.GetGroup(component);

        private static string GroupStateKey(SerializedObject serializedObject, string path, string groupKey) =>
            $"Anvelop.Components.Groups.{serializedObject.targetObject.GetInstanceID()}.{path}.{groupKey.ToUpperInvariant()}";

        // Also supports SO custom inspectors which still use OnInspectorGUI.
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            if (property.serializedObject.isEditingMultipleObjects) return ComponentsMultiEditor.GetHeight(property);
            var height = EditorGUIUtility.singleLineHeight;
            if (!property.isExpanded) return height;
            var requirements = GetRequirementsStatus(property.serializedObject.targetObject, property.propertyPath);
            height += RequirementsHeight(requirements.message) + requirements.missing.Count * 32;
            var list = ComponentEditorOperations.List(property);
            string previousGroup = null;
            var expanded = true;
            for (var i = 0; i < list.arraySize; i++)
            {
                var element = list.GetArrayElementAtIndex(i);
                var groupKey = GroupKey(element.managedReferenceValue as IComponent);
                if (!StringComparer.OrdinalIgnoreCase.Equals(previousGroup, groupKey))
                {
                    if (Container.GetGroup(element.managedReferenceValue as IComponent).Length == 0)
                    {
                        if (previousGroup != null) height += 8;
                        expanded = true;
                    }
                    else
                    {
                        height += EditorGUIUtility.singleLineHeight + 4;
                        expanded = SessionState.GetBool(GroupStateKey(property.serializedObject, property.propertyPath, groupKey), true);
                    }
                    previousGroup = groupKey;
                }
                if (expanded) height += EditorGUI.GetPropertyHeight(element, true) + 4;
            }
            return height + EditorGUIUtility.singleLineHeight + 4;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            if (property.serializedObject.isEditingMultipleObjects)
            {
                ComponentsMultiEditor.OnGUI(position, property, label);
                return;
            }

            EditorGUI.BeginProperty(position, label, property);
            var line = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            ComponentClipboardActions.IMGUIContext(line, property.serializedObject.targetObjects, property.propertyPath);
            var list = ComponentEditorOperations.List(property);
            if (ComponentEditorOperations.Sort(list))
                property.serializedObject.ApplyModifiedProperties();
            var requirements = GetRequirementsStatus(property.serializedObject.targetObject, property.propertyPath);
            var foldoutLine = line;
            if (property.serializedObject.targetObject is ScriptableObject || property.serializedObject.targetObject is MonoBehaviour)
            {
                var isAsset = property.serializedObject.targetObject is ScriptableObject;
                foldoutLine.width -= isAsset ? 242 : 180;
                if (isAsset && GUI.Button(new Rect(line.xMax - 240, line.y, 60, line.height), "Table"))
                    ComponentsTableWindow.OpenFor(property.serializedObject.targetObjects, property.propertyPath);
                if (GUI.Button(new Rect(line.xMax - 176, line.y, 76, line.height), "Validation"))
                    ComponentRequirementsNavigation.OpenValidation(property.serializedObject.targetObjects, property.propertyPath);
                if (GUI.Button(new Rect(line.xMax - 96, line.y, 96, line.height), "Requirement"))
                    ComponentRequirementsNavigation.OpenRequirements(property.serializedObject.targetObjects, property.propertyPath);
            }
            property.isExpanded = EditorGUI.Foldout(foldoutLine, property.isExpanded,
                new GUIContent($"{label.text} ({list.arraySize})" + RequirementsSuffix(requirements), label.tooltip), true);
            if (property.isExpanded)
            {
                EditorGUI.indentLevel++;
                if (!string.IsNullOrEmpty(requirements.message))
                {
                    line.y += line.height + 4;
                    line.height = RequirementsHeight(requirements.message) - 4;
                    EditorGUI.HelpBox(EditorGUI.IndentedRect(line), requirements.message,
                        requirements.hasErrors ? MessageType.Error : MessageType.Warning);
                }
                foreach (var type in requirements.missing)
                {
                    line.y += line.height + 4;
                    line.height = 28;
                    var row = EditorGUI.IndentedRect(line);
                    EditorGUI.DrawRect(row, EditorGUIUtility.isProSkin
                        ? new Color(0.65f, 0.18f, 0.18f, 0.16f) : new Color(0.8f, 0.1f, 0.1f, 0.09f));
                    var content = new Rect(row.x + 4, row.y + 4, Mathf.Max(0, row.width - 64), 20);
                    var indent = EditorGUI.indentLevel;
                    EditorGUI.indentLevel = 0;
                    EditorGUI.LabelField(content, new GUIContent(ObjectNames.NicifyVariableName(type.Name) + " (Missing)", type.FullName));
                    using (new EditorGUI.DisabledScope(!CanAddRequired(property.serializedObject.targetObject, type)))
                        if (GUI.Button(new Rect(row.xMax - 56, row.y + 3, 52, 22), "Add"))
                        {
                            var error = AddRequired(property.serializedObject, property.propertyPath, type);
                            if (error != null) EditorUtility.DisplayDialog("Could not add component", error, "OK");
                        }
                    EditorGUI.indentLevel = indent;
                }
                EditorGUI.BeginChangeCheck();
                string previousGroup = null;
                var expanded = true;
                for (var i = 0; i < list.arraySize; i++)
                {
                    var element = list.GetArrayElementAtIndex(i);
                    var component = element.managedReferenceValue as IComponent;
                    var groupKey = GroupKey(component);
                    if (!StringComparer.OrdinalIgnoreCase.Equals(previousGroup, groupKey))
                    {
                        if (Container.GetGroup(component).Length == 0)
                        {
                            if (previousGroup != null)
                            {
                                var divider = EditorGUI.IndentedRect(new Rect(line.x, line.yMax + 4, line.width, 1));
                                EditorGUI.DrawRect(divider, EditorGUIUtility.isProSkin
                                    ? new Color32(65, 67, 71, 255) : new Color32(193, 197, 204, 255));
                                line.y += 8;
                            }
                            expanded = true;
                        }
                        else
                        {
                            line.y += line.height + 4;
                            line.height = EditorGUIUtility.singleLineHeight;
                            var stateKey = GroupStateKey(property.serializedObject, property.propertyPath, groupKey);
                            expanded = EditorGUI.Foldout(line, SessionState.GetBool(stateKey, true), GroupTitle(component), true);
                            SessionState.SetBool(stateKey, expanded);
                        }
                        previousGroup = groupKey;
                    }
                    if (!expanded) continue;
                    line.y += line.height + 4;
                    line.height = EditorGUI.GetPropertyHeight(element, true);
                    var content = new Rect(line.x, line.y, line.width - 26, line.height);
                    if (Container.ComponentType(component) is Type componentType)
                        ComponentClipboardActions.IMGUIContext(content, property.serializedObject.targetObjects, property.propertyPath, componentType);
                    var name = Container.ComponentType(component)?.Name ?? "Missing component";
                    EditorGUI.PropertyField(content, element, new GUIContent(ObjectNames.NicifyVariableName(name)), true);
                    if (GUI.Button(new Rect(line.xMax - 22, line.y, 22, EditorGUIUtility.singleLineHeight), "−"))
                    {
                        if (ComponentEditorOperations.ConfirmRemoval(ObjectNames.NicifyVariableName(name), property.serializedObject.targetObject))
                            list.DeleteArrayElementAtIndex(i);
                        break;
                    }
                }
                if (EditorGUI.EndChangeCheck())
                {
                    property.serializedObject.ApplyModifiedProperties();
                    ComponentEditorOperations.Sort(ComponentEditorOperations.List(property));
                    property.serializedObject.ApplyModifiedProperties();
                }
                line.y += line.height + 4;
                line.height = EditorGUIUtility.singleLineHeight;
                if (GUI.Button(EditorGUI.IndentedRect(line), "Add Component"))
                    ShowMenu(property.serializedObject, property.propertyPath);
                EditorGUI.indentLevel--;
            }
            EditorGUI.EndProperty();
        }

        private static void ShowMenu(SerializedObject serializedObject, string path)
        {
            ComponentPickerWindow.Show(serializedObject, path);
        }
    }
}
