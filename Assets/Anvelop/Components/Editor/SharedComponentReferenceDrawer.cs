using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    [CustomPropertyDrawer(typeof(SharedComponentReference))]
    internal sealed class SharedComponentReferenceDrawer : PropertyDrawer
    {
        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var root = new VisualElement();
            var marker = property.propertyPath.LastIndexOf("._components.Array.data[", System.StringComparison.Ordinal);
            var containerPath = marker >= 0 ? property.propertyPath.Substring(0, marker) : null;
            ToolbarMenu actions = null;
            var preview = new VisualElement();
            root.Add(preview);
            ComponentEditBuffer buffer = null;
            SerializedObject serialized = null;
            string snapshot = null;
            void Release()
            {
                preview.Unbind();
                preview.Clear();
                serialized?.Dispose(); serialized = null;
                if (buffer != null) { buffer.value = null; Object.DestroyImmediate(buffer); buffer = null; }
            }
            void Refresh()
            {
                if (property.serializedObject.targetObject == null) return;
                var reference = property.managedReferenceValue as SharedComponentReference;
                var value = reference?.Value;
                var json = value == null ? "missing" : ComponentEditBuffer.Serialize(value);
                var key = (reference?.Source != null ? reference.Source.GetInstanceID().ToString() : "none") + json;
                if (snapshot == key) return;
                snapshot = key;
                actions?.RemoveFromHierarchy();
                actions = ComponentsEditorUI.SharedMenu(property.serializedObject, containerPath, reference?.ComponentType,
                    new[] { reference?.Source });
                root.Add(actions);
                Release();
                if (value == null)
                {
                    var title = ComponentsEditorUI.Text(reference?.ComponentType != null
                        ? ObjectNames.NicifyVariableName(reference.ComponentType.Name) : "Shared component", "acmp-row-title");
                    title.AddToClassList("acmp-shared-missing-title");
                    preview.Add(title);
                    preview.Add(new HelpBox("The source asset or its local component is missing. Choose another source or remove this reference.", HelpBoxMessageType.Error));
                    return;
                }
                buffer = ScriptableObject.CreateInstance<ComponentEditBuffer>();
                buffer.hideFlags = ComponentEditBuffer.BufferFlags;
                buffer.value = ComponentEditBuffer.Clone(json);
                serialized = new SerializedObject(buffer);
                var field = serialized.FindProperty("value");
                field.isExpanded = true;
                var display = new PropertyField(field, ObjectNames.NicifyVariableName(value.GetType().Name));
                display.AddToClassList("acmp-component-field");
                display.AddToClassList("acmp-shared-preview");
                display.SetEnabled(false);
                preview.Add(display);
                display.Bind(serialized);
            }
            root.RegisterCallback<AttachToPanelEvent>(_ => { snapshot = null; Refresh(); });
            root.RegisterCallback<DetachFromPanelEvent>(_ => Release());
            root.schedule.Execute(Refresh).Every(300);
            return root;
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            var reference = property.managedReferenceValue as SharedComponentReference;
            if (reference?.Value == null) return 62;
            var buffer = ScriptableObject.CreateInstance<ComponentEditBuffer>();
            buffer.hideFlags = ComponentEditBuffer.BufferFlags;
            buffer.value = reference.Value;
            try
            {
                using (var serialized = new SerializedObject(buffer))
                {
                    var value = serialized.FindProperty("value"); value.isExpanded = true;
                    return 24 + EditorGUI.GetPropertyHeight(value, true);
                }
            }
            finally { buffer.value = null; Object.DestroyImmediate(buffer); }
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var reference = property.managedReferenceValue as SharedComponentReference;
            var line = new Rect(position.x, position.y, position.width - 48, 20);
            using (new EditorGUI.DisabledScope(true)) EditorGUI.ObjectField(line, "Shared · Read only", reference?.Source, typeof(ComponentsAsset), false);
            if (GUI.Button(new Rect(position.xMax - 44, position.y, 44, 20), "Open") && reference?.Source != null) Selection.activeObject = reference.Source;
            position.y += 24; position.height -= 24;
            if (reference?.Value == null) { EditorGUI.HelpBox(position, "Missing shared source or component", MessageType.Error); return; }
            var buffer = ScriptableObject.CreateInstance<ComponentEditBuffer>();
            buffer.hideFlags = ComponentEditBuffer.BufferFlags;
            buffer.value = ComponentEditBuffer.Clone(ComponentEditBuffer.Serialize(reference.Value));
            try
            {
                using (var serialized = new SerializedObject(buffer))
                using (new EditorGUI.DisabledScope(true))
                {
                    var value = serialized.FindProperty("value"); value.isExpanded = true;
                    EditorGUI.PropertyField(position, value, new GUIContent(reference.ComponentType.Name), true);
                }
            }
            finally { buffer.value = null; Object.DestroyImmediate(buffer); }
        }
    }
}
