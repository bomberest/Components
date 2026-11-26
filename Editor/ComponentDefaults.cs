using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    [FilePath("ProjectSettings/AnvelopComponentDefaults.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class ComponentDefaults : ScriptableSingleton<ComponentDefaults>
    {
        [SerializeField] private ComponentsAsset _preset;
        internal ComponentsAsset Preset => _preset;
        internal void SetPreset(ComponentsAsset preset)
        {
            _preset = preset;
            Save(true);
        }

        internal IComponent Create(Type type, UnityEngine.Object owner)
        {
            // Authoring the defaults themselves must start with the component's own defaults.
            var value = _preset != null && _preset != owner ? _preset.Container.FindLocal(type) : null;
            return value == null ? (IComponent)Activator.CreateInstance(type)
                : ComponentEditBuffer.Clone(ComponentEditBuffer.Serialize(value));
        }
    }

    [CustomEditor(typeof(ComponentsAsset)), CanEditMultipleObjects]
    internal sealed class ComponentsAssetEditor : UnityEditor.Editor
    {
        public override UnityEngine.UIElements.VisualElement CreateInspectorGUI()
        {
            var root = new UnityEngine.UIElements.VisualElement();
            ComponentsEditorUI.ApplyTheme(root);
            var defaults = new UnityEditor.UIElements.ObjectField("Project defaults")
            {
                objectType = typeof(ComponentsAsset), allowSceneObjects = false,
                value = ComponentDefaults.instance.Preset,
                tooltip = "Initial values copied into newly added components across the project. Existing components are unchanged."
            };
            defaults.RegisterValueChangedCallback(evt => ComponentDefaults.instance.SetPreset(evt.newValue as ComponentsAsset));
            root.Add(defaults);
            root.Add(new UnityEngine.UIElements.HelpBox("Use this asset for component defaults or shared, read-only references.",
                UnityEngine.UIElements.HelpBoxMessageType.Info));
            root.Add(new UnityEditor.UIElements.PropertyField(serializedObject.FindProperty("_components")));
            return root;
        }
    }
}
