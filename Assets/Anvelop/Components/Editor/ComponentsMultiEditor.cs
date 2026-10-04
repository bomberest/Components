using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
using Container = Anvelop.Components.Components;

namespace Anvelop.Components.Editor
{
    internal static class ComponentsMultiEditor
    {
        private sealed class Row
        {
            internal Type Type;
            internal IComponent Sample;
            internal readonly List<Object> Owners = new List<Object>();
            internal string Title => ObjectNames.NicifyVariableName(Type.Name);
        }

        private sealed class Selection
        {
            internal readonly Object[] Owners;
            internal readonly List<Row> Rows;
            internal readonly Dictionary<Type, List<Object>> Missing = new Dictionary<Type, List<Object>>();
            internal readonly string Errors;
            internal readonly string Signature;
            internal bool Editable => Owners.All(ComponentRequirementsValidator.CanEdit);

            internal Selection(SerializedProperty property, ComponentRequirementsProfile profile = null)
            {
                Owners = property.serializedObject.targetObjects.Where(owner => owner != null).ToArray();
                var rows = new Dictionary<Type, Row>();
                var errors = new HashSet<string>();
                var signature = new StringBuilder();
                foreach (var owner in Owners)
                {
                    signature.Append(owner.EditorId().ToString()).Append(':').Append(ComponentRequirementsValidator.CanEdit(owner));
                    using (var serialized = new SerializedObject(owner))
                    {
                        var container = ComponentRequirementsValidator.FindContainer(serialized, property.propertyPath);
                        if (container == null) continue;
                        var list = ComponentEditorOperations.List(container);
                        for (var i = 0; i < list.arraySize; i++)
                        {
                            var element = list.GetArrayElementAtIndex(i);
                            var component = element.managedReferenceValue as IComponent;
                            if (component == null)
                            {
                                errors.Add($"{owner.name}: a component script is missing. Select this object to restore or remove the entry.");
                                continue;
                            }
                            var type = Container.ComponentType(component) ?? component.GetType();
                            if (component is SharedComponentReference shared)
                                signature.Append("shared:").Append(shared.Source.EditorId().ToString()).Append(shared.Value == null);
                            signature.Append('|').Append(type.AssemblyQualifiedName).Append(':').Append(Container.GetGroup(component));
                            if (!rows.TryGetValue(type, out var row))
                                rows[type] = row = new Row { Type = type, Sample = component };
                            if (!row.Owners.Contains(owner)) row.Owners.Add(owner);
                        }
                    }
                    var status = RequirementsStatus(owner, property.propertyPath, profile);
                    if (status.hasErrors) errors.Add($"{owner.name}: {status.message}");
                    foreach (var type in status.missing)
                    {
                        if (!Missing.TryGetValue(type, out var targets)) Missing[type] = targets = new List<Object>();
                        targets.Add(owner);
                        signature.Append("required:").Append(type.AssemblyQualifiedName);
                    }
                }
                Rows = rows.Values.ToList();
                Rows.Sort((a, b) => ComponentOrderSettings.instance.CompareWithinGroups(a.Sample, b.Sample));
                Errors = string.Join("\n", errors);
                Signature = signature.Append(Errors).Append(ComponentOrderSettings.Revision).ToString();
            }
        }

        private static (string message, List<Type> missing, bool hasErrors) RequirementsStatus(Object owner, string path, ComponentRequirementsProfile profile)
        {
            if (profile == null) return ComponentsDrawer.GetRequirementsStatus(owner, path);
            var result = ComponentRequirementsValidator.Validate(profile, owner);
            return (string.Join("\n", result.Errors), result.Missing, result.Errors.Count > 0);
        }

        /// <summary>
        /// The grouped Components editor, shared by normal inspectors, the requirements
        /// window and the table's Inspector pane. Hosts that are already the table pass
        /// <paramref name="showTableButton"/> as false: opening that table again from its
        /// own pane would do nothing. <paramref name="openSharedSource"/> lets such a host
        /// show the shared source in its own pane instead of selecting it in Unity.
        /// </summary>
        internal static VisualElement CreateGUI(SerializedProperty property, ComponentRequirementsProfile profile = null,
            bool showTableButton = true, Action<ComponentsAsset, Type> openSharedSource = null)
        {
            var serialized = property.serializedObject;
            var path = property.propertyPath;
            var title = property.displayName;
            var root = new VisualElement();
            ComponentsEditorUI.ApplyTheme(root);
            root.AddToClassList("acmp-inspector");
            var foldout = new Foldout { text = title, value = property.isExpanded };
            foldout.AddToClassList("acmp-container");
            root.Add(foldout);
            foldout.tooltip = "Right-click a component to copy it. Right-click the Components header to paste a whole component.";
            ComponentClipboardActions.Attach(foldout, serialized.targetObjects, path, root);
            foldout.RegisterValueChangedCallback(evt =>
            {
                if (evt.target == foldout && serialized.targetObject != null)
                {
                    var current = serialized.FindProperty(path);
                    if (current != null) current.isExpanded = evt.newValue;
                }
            });
            var section = ComponentsEditorUI.Section();
            section.AddToClassList("acmp-inspector-body");
            foldout.Add(section);
            var warning = new HelpBox("", HelpBoxMessageType.Error) { name = "requirementsWarning" };
            section.Add(warning);
            var toolbar = new VisualElement();
            toolbar.AddToClassList("acmp-toolbar");
            toolbar.AddToClassList("acmp-hidden");
            var search = new ToolbarSearchField();
            search.AddToClassList("acmp-search");
            var filter = new PopupField<string>(new List<string> { "All", "Ready", "Missing" }, 0);
            filter.AddToClassList("acmp-filter");
            toolbar.Add(search);
            toolbar.Add(filter);
            section.Add(toolbar);
            var actions = new VisualElement();
            actions.AddToClassList("acmp-header-actions");
            var filterButton = ComponentsEditorUI.Button("Filter", () =>
            {
                var show = toolbar.ClassListContains("acmp-hidden");
                toolbar.EnableInClassList("acmp-hidden", !show);
                if (show) { foldout.value = true; search.Focus(); }
                else { search.value = ""; filter.value = "All"; }
            });
            filterButton.AddToClassList("acmp-header-button");
            actions.Add(filterButton);
            if (profile == null && ComponentRequirementsValidator.IsSupportedOwner(serialized.targetObject.GetType()))
            {
                root.AddToClassList("acmp-has-requirement");
                var requirement = ComponentsEditorUI.Button("Requirement", () =>
                    ComponentRequirementsNavigation.OpenRequirements(serialized.targetObjects, path));
                requirement.name = "openRequirements";
                requirement.tooltip = "Open Validation on the Requirements tab for this type and container";
                requirement.AddToClassList("acmp-header-button");
                actions.Add(requirement);
                var validation = ComponentsEditorUI.Button("Validation", () =>
                    ComponentRequirementsNavigation.OpenValidation(serialized.targetObjects, path));
                validation.name = "openValidation";
                validation.tooltip = "Validate this type and edit matching objects";
                validation.AddToClassList("acmp-header-button");
                actions.Add(validation);
            }
            if (showTableButton) ComponentsEditorUI.AddTableButton(actions, serialized, path);
            var add = ComponentsEditorUI.Button("+ Add", () =>
            {
                foldout.value = true;
                ComponentPickerWindow.Show(serialized, path);
            }, true);
            add.AddToClassList("acmp-header-button");
            actions.Add(add);
            foldout.Insert(0, actions);
            var rows = new VisualElement();
            rows.AddToClassList("acmp-list");
            section.Add(rows);
            var sessions = new List<ComponentMultiEditSession>();
            var expanded = new Dictionary<Type, bool>();
            var entries = new List<(VisualElement row, string text, bool missing)>();
            var groups = new List<VisualElement>();
            string signature = null;
            var pending = false;

            void ApplyFilter()
            {
                var query = (search.value ?? "").Trim();
                foreach (var entry in entries)
                    entry.row.EnableInClassList("acmp-hidden",
                        entry.text.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
                        || (filter.value != "All" && (filter.value == "Missing") != entry.missing));
                foreach (var group in groups)
                    group.EnableInClassList("acmp-hidden", !group.Query<VisualElement>(className: "acmp-row").ToList()
                        .Any(row => !row.ClassListContains("acmp-hidden")));
            }

            void Clear()
            {
                rows.Unbind();
                rows.Clear();
                foreach (var session in sessions) session.Dispose();
                sessions.Clear();
                entries.Clear();
                groups.Clear();
                signature = null;
            }

            void QueueRefresh()
            {
                if (pending) return;
                pending = true;
                root.schedule.Execute(Refresh);
            }

            void Refresh()
            {
                pending = false;
                if (serialized.targetObject == null) return;
                serialized.UpdateIfRequiredOrScript();
                var current = serialized.FindProperty(path);
                if (current == null) return;
                var selection = new Selection(current, profile);
                foldout.text = $"{title} ({selection.Rows.Count})"
                    + (selection.Missing.Count > 0 ? $" — Missing {selection.Missing.Count}" : "");
                warning.text = selection.Errors;
                warning.EnableInClassList("acmp-hidden", string.IsNullOrEmpty(selection.Errors));
                add.SetEnabled(selection.Editable);
                if (signature == selection.Signature)
                {
                    foreach (var session in sessions) session.Sync();
                    return;
                }
                Clear();
                signature = selection.Signature;
                foreach (var missing in selection.Missing.OrderBy(item => item.Key.FullName))
                {
                    var type = missing.Key;
                    var row = new VisualElement { userData = type };
                    row.AddToClassList("acmp-required-missing-row");
                    row.Add(ComponentsEditorUI.Text(ObjectNames.NicifyVariableName(type.Name), "acmp-row-title"));
                    row.Add(ComponentsEditorUI.Text(selection.Owners.Length == 1 ? "Missing"
                        : $"Missing on {missing.Value.Count}/{selection.Owners.Length}", "acmp-badge"));
                    var repair = ComponentsEditorUI.Button("Add", () =>
                    {
                        // Revalidate after profile/selection changes before applying a delayed click.
                        var targets = missing.Value.Where(owner => owner != null
                            && RequirementsStatus(owner, path, profile).missing.Contains(type)).ToArray();
                        ComponentEditorOperations.Add(targets, path, type);
                        QueueRefresh();
                    });
                    repair.SetEnabled(selection.Editable && ComponentEditorOperations.Types.Contains(type));
                    row.Add(repair);
                    rows.Add(row);
                    entries.Add((row, type.FullName, true));
                }
                string previousGroup = null;
                VisualElement category = null;
                foreach (var item in selection.Rows)
                {
                    var groupName = Container.GetGroup(item.Sample);
                    if (category == null || !StringComparer.OrdinalIgnoreCase.Equals(previousGroup, groupName))
                    {
                        if (groupName.Length == 0)
                        {
                            category = new VisualElement();
                            category.AddToClassList("acmp-ungrouped");
                        }
                        else
                        {
                            var key = $"Anvelop.Components.Groups.{serialized.targetObject.EditorId()}.{path}.GROUP:{groupName.ToUpperInvariant()}";
                            var groupFoldout = new Foldout { text = groupName, value = SessionState.GetBool(key, true) };
                            groupFoldout.AddToClassList("acmp-group");
                            if (typeof(ISystemComponent).IsAssignableFrom(item.Type)) groupFoldout.AddToClassList("acmp-system-group");
                            groupFoldout.RegisterValueChangedCallback(evt =>
                            {
                                if (evt.target == groupFoldout) SessionState.SetBool(key, evt.newValue);
                            });
                            category = groupFoldout;
                        }
                        groups.Add(category);
                        if (typeof(ISystemComponent).IsAssignableFrom(item.Type)) rows.Insert(0, category);
                        else rows.Add(category);
                        previousGroup = groupName;
                    }
                    var row = new VisualElement { userData = item.Type };
                    row.AddToClassList("acmp-row");
                    if (typeof(ISystemComponent).IsAssignableFrom(item.Type)) row.AddToClassList("acmp-system-component");
                    ComponentsEditorUI.AddComponentMenu(row, item.Type, profile);
                    ComponentsEditorUI.AddSharingMenu(row, serialized, path, item.Type);
                    ComponentClipboardActions.Attach(row, serialized.targetObjects, path, root, item.Type);
                    var fields = new VisualElement();
                    fields.AddToClassList("acmp-fields");
                    var present = item.Owners.ToArray();
                    var session = new ComponentMultiEditSession(present, path, item.Type);
                    if (expanded.TryGetValue(item.Type, out var isExpanded)) session.Property.isExpanded = isExpanded;
                    if (session.IsReadOnly) session.Property.isExpanded = true;
                    sessions.Add(session);
                    var label = item.Title + (present.Length < selection.Owners.Length ? $" ({present.Length}/{selection.Owners.Length} objects)" : "");
                    var field = new PropertyField(session.Property, label) { tooltip = item.Type.FullName };
                    field.AddToClassList("acmp-component-field");
                    field.SetEnabled(selection.Editable && !session.IsReadOnly);
                    fields.Add(field);
                    field.Bind(session.Serialized);
                    if (session.IsReadOnly) field.schedule.Execute(() =>
                    {
                        var previewFoldout = field.Q<Foldout>();
                        if (previewFoldout != null) previewFoldout.value = true;
                    });
                    field.RegisterCallback<SerializedPropertyChangeEvent>(evt =>
                    {
                        if (field.panel == null) return;
                        session.Commit(evt.changedProperty.propertyPath);
                        QueueRefresh();
                    });
                    field.RegisterCallback<ChangeEvent<bool>>(_ => expanded[item.Type] = session.Property.isExpanded);
                    if (session.IsReadOnly)
                    {
                        var sources = new List<ComponentsAsset>();
                        foreach (var owner in present)
                            using (var sourceObject = new SerializedObject(owner))
                            {
                                var sourceContainer = ComponentRequirementsValidator.FindContainer(sourceObject, path);
                                var sourceElement = ComponentEditorOperations.Find(sourceContainer, item.Type);
                                if (sourceElement?.managedReferenceValue is SharedComponentReference reference) sources.Add(reference.Source);
                            }
                        field.AddToClassList("acmp-shared-preview");
                        fields.Add(ComponentsEditorUI.SharedMenu(serialized, path, item.Type, sources.ToArray(),
                            sources.Count < present.Length, openSharedSource));
                    }
                    row.Add(fields);
                    if (present.Length < selection.Owners.Length)
                    {
                        var fill = ComponentsEditorUI.Button("Add", () =>
                        {
                            ComponentEditorOperations.Add(selection.Owners, path, item.Type);
                            QueueRefresh();
                        });
                        fill.tooltip = "Add to selected objects where this component is absent";
                        fill.SetEnabled(selection.Editable && ComponentEditorOperations.Types.Contains(item.Type));
                        row.Add(fill);
                    }
                    var remove = ComponentsEditorUI.Button("−", () =>
                    {
                        if (!ComponentEditorOperations.ConfirmRemoval(item.Title, present.Length)) return;
                        ComponentEditorOperations.Remove(present, path, item.Type);
                        QueueRefresh();
                    });
                    remove.AddToClassList("acmp-remove");
                    remove.SetEnabled(selection.Editable);
                    row.Add(remove);
                    category.Add(row);
                    entries.Add((row, label + " " + item.Type.FullName + " " + Container.GetGroup(item.Sample), false));
                }
                ApplyFilter();
            }

            var ownerIds = serialized.targetObjects.Select(owner => owner.EditorId()).ToHashSet();
            void UndoRedo()
            {
                Clear();
                QueueRefresh();
            }
            void Changed(ref ObjectChangeEventStream stream)
            {
                for (var i = 0; i < stream.length; i++)
                {
                    if (stream.GetEventType(i) == ObjectChangeKind.ChangeAssetObjectProperties)
                    {
                        stream.GetChangeAssetObjectPropertiesEvent(i, out var change);
                        if (ownerIds.Contains(change.EditorId())
                            || change.EditorObject() is ComponentRequirementsProfile
                            || change.EditorObject() is ComponentsAsset)
                            QueueRefresh();
                    }
                    else if (stream.GetEventType(i) == ObjectChangeKind.ChangeGameObjectOrComponentProperties)
                    {
                        stream.GetChangeGameObjectOrComponentPropertiesEvent(i, out var change);
                        if (ownerIds.Contains(change.EditorId())) QueueRefresh();
                    }
                }
            }
            search.RegisterValueChangedCallback(_ => ApplyFilter());
            filter.RegisterValueChangedCallback(_ => ApplyFilter());
            root.TrackSerializedObjectValue(serialized, _ => QueueRefresh());
            root.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                Undo.undoRedoPerformed += UndoRedo;
                EditorApplication.projectChanged += QueueRefresh;
                ComponentOrderSettings.Changed += QueueRefresh;
                ObjectChangeEvents.changesPublished += Changed;
                QueueRefresh();
            });
            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                Undo.undoRedoPerformed -= UndoRedo;
                EditorApplication.projectChanged -= QueueRefresh;
                ComponentOrderSettings.Changed -= QueueRefresh;
                ObjectChangeEvents.changesPublished -= Changed;
                Clear();
                pending = false;
            });
            return root;
        }

        private static string StateKey(SerializedProperty property, Type type) =>
            $"Anvelop.Components.Multi.{property.serializedObject.targetObject.EditorId()}.{property.propertyPath}.{type.FullName}";

        internal static float GetHeight(SerializedProperty property)
        {
            var height = EditorGUIUtility.singleLineHeight + 4;
            if (!property.isExpanded) return height;
            var selection = new Selection(property);
            if (selection.Errors.Length > 0) height += 56;
            height += selection.Missing.Count * 32;
            foreach (var row in selection.Rows)
                using (var session = new ComponentMultiEditSession(row.Owners.ToArray(), property.propertyPath, row.Type))
                {
                    session.Property.isExpanded = SessionState.GetBool(StateKey(property, row.Type), false);
                    height += EditorGUI.GetPropertyHeight(session.Property, true) + 4;
                }
            return height + EditorGUIUtility.singleLineHeight + 4;
        }

        internal static void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);
            var selection = new Selection(property);
            var line = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            ComponentClipboardActions.IMGUIContext(line, property.serializedObject.targetObjects, property.propertyPath);
            var header = line;
            var isAsset = property.serializedObject.targetObject is ScriptableObject;
            header.width -= isAsset ? 242 : 180;
            if (isAsset && GUI.Button(new Rect(line.xMax - 240, line.y, 60, line.height), "Table"))
                ComponentsTableWindow.OpenFor(property.serializedObject.targetObjects, property.propertyPath);
            property.isExpanded = EditorGUI.Foldout(header, property.isExpanded,
                $"{label.text} ({selection.Owners.Length} objects)", true);
            if (GUI.Button(new Rect(line.xMax - 176, line.y, 76, line.height), "Validation"))
                ComponentRequirementsNavigation.OpenValidation(property.serializedObject.targetObjects, property.propertyPath);
            if (GUI.Button(new Rect(line.xMax - 96, line.y, 96, line.height), "Requirement"))
                ComponentRequirementsNavigation.OpenRequirements(property.serializedObject.targetObjects, property.propertyPath);
            if (property.isExpanded)
            {
                if (selection.Errors.Length > 0)
                {
                    line.y += line.height + 4;
                    line.height = 52;
                    EditorGUI.HelpBox(line, selection.Errors, MessageType.Error);
                }
                using (new EditorGUI.DisabledScope(!selection.Editable))
                {
                    foreach (var missing in selection.Missing.OrderBy(item => item.Key.FullName))
                    {
                        line.y += line.height + 4;
                        line.height = 28;
                        EditorGUI.DrawRect(line, new Color(0.75f, 0.15f, 0.15f, 0.12f));
                        EditorGUI.LabelField(new Rect(line.x + 4, line.y + 4, line.width - 60, 20),
                            $"{ObjectNames.NicifyVariableName(missing.Key.Name)} (Missing on {missing.Value.Count}/{selection.Owners.Length})");
                        using (new EditorGUI.DisabledScope(!ComponentEditorOperations.Types.Contains(missing.Key)))
                            if (GUI.Button(new Rect(line.xMax - 54, line.y + 3, 50, 22), "Add"))
                                ComponentEditorOperations.Add(missing.Value.ToArray(), property.propertyPath, missing.Key);
                    }
                    foreach (var row in selection.Rows)
                    {
                        using (var session = new ComponentMultiEditSession(row.Owners.ToArray(), property.propertyPath, row.Type))
                        {
                            var value = session.Property;
                            var key = StateKey(property, row.Type);
                            value.isExpanded = SessionState.GetBool(key, false);
                            line.y += line.height + 4;
                            line.height = EditorGUI.GetPropertyHeight(value, true);
                            ComponentClipboardActions.IMGUIContext(line, property.serializedObject.targetObjects, property.propertyPath, row.Type);
                            var partial = row.Owners.Count < selection.Owners.Length;
                            var content = new Rect(line.x, line.y, line.width - (partial ? 82 : 26), line.height);
                            EditorGUI.BeginChangeCheck();
                            using (new EditorGUI.DisabledScope(session.IsReadOnly))
                            EditorGUI.PropertyField(content, value, new GUIContent(row.Title
                                + (partial ? $" ({row.Owners.Count}/{selection.Owners.Length})" : "")), true);
                            SessionState.SetBool(key, value.isExpanded);
                            if (EditorGUI.EndChangeCheck()) session.Commit();
                            if (partial)
                                using (new EditorGUI.DisabledScope(!ComponentEditorOperations.Types.Contains(row.Type)))
                                    if (GUI.Button(new Rect(line.xMax - 78, line.y, 50, EditorGUIUtility.singleLineHeight), "Add"))
                                        ComponentEditorOperations.Add(selection.Owners, property.propertyPath, row.Type);
                            if (GUI.Button(new Rect(line.xMax - 22, line.y, 22, EditorGUIUtility.singleLineHeight), "−")
                                && ComponentEditorOperations.ConfirmRemoval(row.Title, row.Owners.Count))
                                ComponentEditorOperations.Remove(row.Owners.ToArray(), property.propertyPath, row.Type);
                        }
                    }
                    line.y += line.height + 4;
                    line.height = EditorGUIUtility.singleLineHeight;
                    if (GUI.Button(line, "Add Component")) ComponentPickerWindow.Show(property.serializedObject, property.propertyPath);
                }
            }
            EditorGUI.EndProperty();
        }
    }
}
