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
        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            ComponentsEditorUI.ApplyTheme(root);
            root.AddToClassList("acmp-profile-inspector");
            var settings = ComponentsEditorUI.Section("Target type");
            var script = new ObjectField("Target Script")
            {
                name = "assetScriptPicker", objectType = typeof(MonoScript), allowSceneObjects = false,
                tooltip = "Choose the ScriptableObject or MonoBehaviour script using the picker, or drag it here."
            };
            script.AddToClassList("acmp-profile-field");
            script.BindProperty(serializedObject.FindProperty("_assetScript"));
            settings.Add(script);
            var container = new PopupField<string>("Container") { name = "containerPicker" };
            container.AddToClassList("acmp-profile-field");
            settings.Add(container);
            var hint = ComponentsEditorUI.Text("", "acmp-muted");
            settings.Add(hint);
            root.Add(settings);

            var requirements = ComponentsEditorUI.Section();
            var header = new VisualElement();
            header.AddToClassList("acmp-toolbar");
            header.Add(ComponentsEditorUI.Text("Required components", "acmp-row-title"));
            header.Add(ComponentsEditorUI.Button("+ Add", () =>
                ComponentPickerWindow.ShowRequirements((ComponentRequirementsProfile)target), true));
            requirements.Add(header);
            var rows = new VisualElement();
            requirements.Add(rows);
            root.Add(requirements);
            var open = ComponentsEditorUI.Button("Open validation", () =>
                ComponentRequirementsWindow.Open((ComponentRequirementsProfile)target));
            root.Add(open);
            string lastTypes = null;

            void Refresh()
            {
                if (target == null) return;
                serializedObject.UpdateIfRequiredOrScript();
                var profile = (ComponentRequirementsProfile)target;
                var paths = ComponentContainerPaths.Find(profile.AssetType).ToList();
                var effectivePath = profile.ContainerPath;
                container.choices = paths.Count > 0 ? paths : new System.Collections.Generic.List<string> { "No Components field" };
                container.SetValueWithoutNotify(effectivePath ?? (paths.Count > 1 ? "Choose a container…" : "No Components field"));
                container.SetEnabled(paths.Count > 1);
                hint.text = paths.Count == 1 ? "Container detected automatically by its Components type."
                    : paths.Count > 1 ? "This type has several containers. Choose which one this profile describes."
                    : "Choose a ScriptableObject or MonoBehaviour script containing a serialized Components field.";
                // Persist the repaired name when inspecting a profile; scanning remains read-only.
                var storedPath = serializedObject.FindProperty("_containerPath");
                if (effectivePath != null && storedPath.stringValue != effectivePath)
                {
                    storedPath.stringValue = effectivePath;
                    serializedObject.ApplyModifiedProperties();
                }
                var signature = string.Join("|", profile.RequiredTypes);
                if (signature == lastTypes) return;
                lastTypes = signature;
                rows.Clear();
                var types = serializedObject.FindProperty("_requiredTypes");
                for (var i = 0; i < types.arraySize; i++)
                {
                    var name = types.GetArrayElementAtIndex(i).stringValue;
                    var type = ComponentRequirementsProfile.ResolveType(name);
                    var row = new VisualElement { tooltip = type?.FullName ?? name };
                    row.AddToClassList("acmp-profile-component");
                    var details = new VisualElement();
                    details.AddToClassList("acmp-picker-details");
                    details.Add(ComponentsEditorUI.Text(type != null ? ObjectNames.NicifyVariableName(type.Name) : "Missing type", "acmp-picker-name"));
                    details.Add(ComponentsEditorUI.Text(type?.Namespace ?? name, "acmp-picker-namespace"));
                    row.Add(details);
                    var remove = ComponentsEditorUI.Button("−", () =>
                    {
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
                    rows.Add(ComponentsEditorUI.Text("No requirements yet. Add the components this type must contain.", "acmp-muted"));
            }

            container.RegisterValueChangedCallback(evt =>
            {
                if (!ComponentContainerPaths.Find(((ComponentRequirementsProfile)target).AssetType).Contains(evt.newValue)) return;
                serializedObject.Update();
                serializedObject.FindProperty("_containerPath").stringValue = evt.newValue;
                serializedObject.ApplyModifiedProperties();
            });
            root.TrackSerializedObjectValue(serializedObject, _ => Refresh());
            Refresh();
            return root;
        }
    }
}
