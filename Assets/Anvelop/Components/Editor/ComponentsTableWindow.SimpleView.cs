using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        [SerializeField] private bool _simpleView = true;
        internal static string SimpleViewPreferenceKey => "Anvelop.Components.Table.SimpleView." + Application.dataPath;
        private readonly Dictionary<UnityEngine.Object, Dictionary<Type, IComponent>> _simpleRows =
            new Dictionary<UnityEngine.Object, Dictionary<Type, IComponent>>();

        private void ConfigureSimpleView(VisualElement toolbar)
        {
            var toggle = new ToolbarToggle
            {
                text = "Simple view", name = "simpleView", value = _simpleView,
                tooltip = "Show lightweight text cells for faster scrolling. Double-click or press F2 to edit a value."
            };
            toggle.AddToClassList("acmp-simple-view");
            toggle.EnableInClassList("acmp-simple-view-active", _simpleView);
            toggle.RegisterValueChangedCallback(evt => SetSimpleView(evt.newValue));
            toolbar.Add(toggle);
        }

        private void SetSimpleView(bool simple)
        {
            if (_simpleView == simple) return;
            _simpleView = simple;
            EditorPrefs.SetBool(SimpleViewPreferenceKey, simple);
            rootVisualElement.Q<ToolbarToggle>("simpleView")?.EnableInClassList("acmp-simple-view-active", simple);
            _simpleRows.Clear();
            // Changing presentation releases native editors, including pooled ones,
            // while selection addresses and column/pin preferences stay in the window.
            ReleaseCells();
            _table.Rebuild();
            UpdateCellSelection();
            QueueGroupLayout();
        }

        private IComponent SimpleComponent(UnityEngine.Object owner, Type type)
        {
            if (!_simpleRows.TryGetValue(owner, out var components))
            {
                components = new Dictionary<Type, IComponent>();
                using (var serialized = new SerializedObject(owner))
                {
                    var container = ComponentRequirementsValidator.FindContainer(serialized, _containerPath);
                    var list = container == null ? null : ComponentEditorOperations.List(container);
                    for (var i = 0; list != null && i < list.arraySize; i++)
                    {
                        var raw = list.GetArrayElementAtIndex(i).managedReferenceValue as IComponent;
                        var componentType = Components.ComponentType(raw);
                        if (componentType != null && !components.ContainsKey(componentType)) components[componentType] = raw;
                    }
                }
                _simpleRows[owner] = components;
            }
            return components.TryGetValue(type, out var value) ? value : null;
        }

        private sealed class SimpleField
        {
            private readonly List<FieldInfo> fields = new List<FieldInfo>();
            internal readonly bool Supported;
            internal readonly bool ObjectReference;

            internal SimpleField(Type type, string path)
            {
                foreach (var segment in path.Split('.'))
                {
                    FieldInfo field = null;
                    for (var current = type; current != null && field == null; current = current.BaseType)
                        field = current.GetField(segment, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    if (field == null) { fields.Clear(); return; }
                    fields.Add(field); type = field.FieldType;
                }
                ObjectReference = typeof(UnityEngine.Object).IsAssignableFrom(type);
                Supported = type.IsEnum || type == typeof(string) || type == typeof(bool) || type == typeof(char)
                    || type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
                    || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)
                    || type == typeof(float) || type == typeof(double) || typeof(UnityEngine.Object).IsAssignableFrom(type)
                    || type == typeof(Color) || type == typeof(Vector2) || type == typeof(Vector3) || type == typeof(Vector4)
                    || type == typeof(Vector2Int) || type == typeof(Vector3Int) || type == typeof(Quaternion)
                    || type == typeof(LayerMask) || type == typeof(Hash128);
            }

            internal bool Read(IComponent component, out object value)
            {
                value = component;
                if (fields.Count == 0 || component == null) return false;
                foreach (var field in fields)
                {
                    if (value == null) return false;
                    value = field.GetValue(value);
                }
                return true;
            }
        }

        private static string SimpleValue(object value, bool objectReference)
        {
            if (objectReference && value == null) return "None";
            if (value is UnityEngine.Object asset) return asset != null ? asset.name : "None";
            if (value is LayerMask mask) return mask.value.ToString(CultureInfo.InvariantCulture);
            var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            // Full strings remain available in the editor and clipboard.
            if (text.Length > 256) text = text.Substring(0, 256) + "…";
            return text.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        }
    }
}
