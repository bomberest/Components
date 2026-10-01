using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    [CustomEditor(typeof(ComponentRequirementsProfile))]
    public sealed class ComponentRequirementsProfileEditor : UnityEditor.Editor
    {
        internal System.Action<ComponentRequirementsProfile> NavigateToProfile;
        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            ComponentsEditorUI.ApplyTheme(root);
            root.AddToClassList("acmp-profile-inspector");
            var settings = ComponentsEditorUI.Section();
            string RoleLabel(ComponentRequirementsProfile.ProfileRole value) => value == ComponentRequirementsProfile.ProfileRole.Validation ? "Validation" : "Requirements only";
            var role = new PopupField<ComponentRequirementsProfile.ProfileRole>("Profile role",
                new System.Collections.Generic.List<ComponentRequirementsProfile.ProfileRole>
                { ComponentRequirementsProfile.ProfileRole.Validation, ComponentRequirementsProfile.ProfileRole.RequirementsOnly },
                ((ComponentRequirementsProfile)target).Role, RoleLabel, RoleLabel)
            {
                name = "profileRolePicker",
                tooltip = "Validation profiles apply to objects of the selected type. Requirements only profiles provide their requirements to children and never validate objects directly."
            };
            role.AddToClassList("acmp-profile-field");
            settings.Add(role);
            var roleHint = new HelpBox("This profile provides requirements to children only. Its target type is ignored; select a child Validation profile to validate objects.", HelpBoxMessageType.Info)
            { name = "requirementsOnlyHint" };
            settings.Add(roleHint);
            var script = new PopupField<MonoScript>("Type")
            {
                name = "assetScriptPicker",
                formatSelectedValueCallback = ComponentOwnerTypes.Label, formatListItemCallback = ComponentOwnerTypes.Label,
                tooltip = "Choose the type validated by this profile. To provide requirements to children without validating objects, use Profile role: Requirements only."
            };
            script.AddToClassList("acmp-profile-field");
            settings.Add(script);
            var parent = new ObjectField("Parent")
            {
                name = "parentProfilePicker", objectType = typeof(ComponentRequirementsProfile), allowSceneObjects = false,
                tooltip = "Inherit required components from this profile. Script and Container remain local."
            };
            parent.AddToClassList("acmp-profile-field");
            settings.Add(parent);
            var inheritanceError = new HelpBox("", HelpBoxMessageType.Error);
            inheritanceError.AddToClassList("acmp-hidden");
            settings.Add(inheritanceError);
            var container = new PopupField<string>("Container") { name = "containerPicker" };
            container.AddToClassList("acmp-profile-field");
            settings.Add(container);
            var hint = ComponentsEditorUI.Text("", "acmp-muted");
            settings.Add(hint);
            root.Add(settings);

            var inheritedSection = ComponentsEditorUI.Section("Inherited requirements");
            root.Add(inheritedSection);

            var requirements = ComponentsEditorUI.Section();
            var header = new VisualElement();
            header.AddToClassList("acmp-toolbar");
            header.Add(ComponentsEditorUI.Text("Own requirements", "acmp-row-title"));
            header.Add(ComponentsEditorUI.Button("+ Add", () =>
                ComponentPickerWindow.ShowRequirements((ComponentRequirementsProfile)target), true));
            requirements.Add(header);
            var rows = new VisualElement();
            requirements.Add(rows);
            root.Add(requirements);
            var open = ComponentsEditorUI.Button("Open validation", () =>
                ComponentRequirementsWindow.Open((ComponentRequirementsProfile)target));
            open.AddToClassList("acmp-profile-open");
            root.Add(open);
            string lastTypes = null;
            string parentSelectionError = null;

            void Refresh()
            {
                if (target == null) return;
                serializedObject.UpdateIfRequiredOrScript();
                var profile = (ComponentRequirementsProfile)target;
                role.SetValueWithoutNotify(profile.Role);
                roleHint.EnableInClassList("acmp-hidden", profile.IsValidationProfile);
                script.EnableInClassList("acmp-hidden", !profile.IsValidationProfile);
                open.text = profile.IsValidationProfile ? "Open validation" : "Open requirements";
                var choices = ComponentOwnerTypes.Scripts(true);
                if (script.choices == null || script.choices.Count != choices.Count + 1 || !script.choices.Skip(1).SequenceEqual(choices))
                    script.choices = new[] { (MonoScript)null }.Concat(choices).ToList();
                script.SetValueWithoutNotify(serializedObject.FindProperty("_assetScript").objectReferenceValue as MonoScript);
                parent.SetValueWithoutNotify(profile.Parent);
                var resolved = profile.GetRequirements(out var chainError);
                inheritanceError.text = parentSelectionError ?? chainError ?? "";
                inheritanceError.EnableInClassList("acmp-hidden", string.IsNullOrEmpty(inheritanceError.text));
                var paths = ComponentContainerPaths.Find(profile.AssetType).ToList();
                var effectivePath = profile.ContainerPath;
                container.choices = paths.Count > 0 ? paths : new System.Collections.Generic.List<string> { "No Components field" };
                container.SetValueWithoutNotify(effectivePath ?? (paths.Count > 1 ? "Choose a container…" : "No Components field"));
                container.SetEnabled(paths.Count > 1);
                container.EnableInClassList("acmp-hidden", !profile.IsValidationProfile || paths.Count == 1);
                hint.EnableInClassList("acmp-hidden", !profile.IsValidationProfile || paths.Count == 1);
                hint.text = paths.Count == 1 ? "Container detected automatically by its Components type."
                    : paths.Count > 1 ? "This type has several containers. Choose which one this profile describes."
                    : "Choose a type with a serialized Components field, or use Requirements only for a shared requirements profile.";
                // Persist the repaired name when inspecting a profile; scanning remains read-only.
                var storedPath = serializedObject.FindProperty("_containerPath");
                if (profile.IsValidationProfile && effectivePath != null && storedPath.stringValue != effectivePath)
                {
                    storedPath.stringValue = effectivePath;
                    serializedObject.ApplyModifiedProperties();
                }
                var signature = string.Join("|", profile.RequiredTypes) + ";" + string.Join("|", resolved
                    .Select(item => item.TypeName + ":" + item.Source.GetInstanceID() + ":" + item.Source.name));
                if (signature == lastTypes) return;
                lastTypes = signature;
                inheritedSection.Clear();
                var inherited = resolved.Where(item => item.Source != profile).ToList();
                inheritedSection.EnableInClassList("acmp-hidden", inherited.Count == 0);
                inheritedSection.Add(ComponentsEditorUI.Text("Inherited requirements", "acmp-section-title"));
                foreach (var requirement in inherited)
                {
                    var inheritedType = ComponentRequirementsProfile.ResolveType(requirement.TypeName);
                    var row = new VisualElement { tooltip = requirement.TypeName };
                    row.AddToClassList("acmp-profile-component");
                    row.Add(ComponentsEditorUI.Text(inheritedType != null
                        ? ObjectNames.NicifyVariableName(inheritedType.Name) : "Missing type", "acmp-row-title"));
                    var source = ComponentsEditorUI.Button("From " + requirement.Source.name, () =>
                    {
                        if (NavigateToProfile != null) { NavigateToProfile(requirement.Source); return; }
                        Selection.activeObject = requirement.Source;
                        EditorGUIUtility.PingObject(requirement.Source);
                    });
                    source.tooltip = "Edit this requirement in its defining profile";
                    row.Add(source);
                    inheritedSection.Add(row);
                }
                rows.Clear();
                var types = serializedObject.FindProperty("_requiredTypes");
                for (var i = 0; i < types.arraySize; i++)
                {
                    var name = types.GetArrayElementAtIndex(i).stringValue;
                    var type = ComponentRequirementsProfile.ResolveType(name);
                    var row = new VisualElement { tooltip = type?.FullName ?? name };
                    if (inherited.Any(item => item.TypeName == name))
                        row.tooltip += "\nAlso inherited. Removing this local entry keeps the inherited requirement.";
                    row.AddToClassList("acmp-profile-component");
                    var details = new VisualElement();
                    details.AddToClassList("acmp-picker-details");
                    details.Add(ComponentsEditorUI.Text(type != null ? ObjectNames.NicifyVariableName(type.Name) : "Missing type", "acmp-picker-name"));
                    details.Add(ComponentsEditorUI.Text(type?.Namespace ?? name, "acmp-picker-namespace"));
                    row.Add(details);
                    var remove = ComponentsEditorUI.Button("−", () =>
                    {
                        if (target == null || !ComponentEditorOperations.ConfirmRemoval(
                            type != null ? ObjectNames.NicifyVariableName(type.Name) : name, target, true)) return;
                        serializedObject.Update();
                        var current = serializedObject.FindProperty("_requiredTypes");
                        for (var index = current.arraySize - 1; index >= 0; index--)
                            if (current.GetArrayElementAtIndex(index).stringValue == name)
                                current.DeleteArrayElementAtIndex(index);
                        serializedObject.ApplyModifiedProperties();
                        Refresh();
                    });
                    remove.tooltip = "Remove requirement";
                    row.Add(remove);
                    rows.Add(row);
                }
                if (types.arraySize == 0)
                    rows.Add(ComponentsEditorUI.Text("No own requirements.", "acmp-muted"));
            }

            role.RegisterValueChangedCallback(evt =>
            {
                serializedObject.Update();
                serializedObject.FindProperty("_role").enumValueIndex = (int)evt.newValue;
                serializedObject.ApplyModifiedProperties();
                Refresh();
            });

            script.RegisterValueChangedCallback(evt =>
            {
                if (!script.choices.Contains(evt.newValue)) return;
                serializedObject.Update();
                serializedObject.FindProperty("_assetScript").objectReferenceValue = evt.newValue;
                serializedObject.ApplyModifiedProperties();
                Refresh();
            });

            parent.RegisterValueChangedCallback(evt =>
            {
                var profile = (ComponentRequirementsProfile)target;
                var candidate = evt.newValue as ComponentRequirementsProfile;
                if (!profile.CanSetParent(candidate))
                {
                    parentSelectionError = "This Parent would create or inherit a cycle. Choose another profile.";
                    Refresh();
                    return;
                }
                parentSelectionError = null;
                serializedObject.Update();
                serializedObject.FindProperty("_parent").objectReferenceValue = candidate;
                serializedObject.ApplyModifiedProperties();
                Refresh();
            });

            container.RegisterValueChangedCallback(evt =>
            {
                if (!ComponentContainerPaths.Find(((ComponentRequirementsProfile)target).AssetType).Contains(evt.newValue)) return;
                serializedObject.Update();
                serializedObject.FindProperty("_containerPath").stringValue = evt.newValue;
                serializedObject.ApplyModifiedProperties();
            });
            root.TrackSerializedObjectValue(serializedObject, _ => Refresh());
            // Ancestor profiles can change in another Inspector while this one is locked.
            root.schedule.Execute(Refresh).Every(300);
            Refresh();
            return root;
        }
    }
}
