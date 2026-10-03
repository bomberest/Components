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
            UpdateTableRowHeight(false);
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
            internal readonly bool ColorValue;
            internal readonly bool Alignable;
            internal readonly bool ImageValue;
            internal readonly bool MultilineValue;
            internal readonly Type ValueType;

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
                ValueType = type;
                var lastField = fields[fields.Count - 1];
                MultilineValue = lastField.IsDefined(typeof(TextAreaAttribute), true) || lastField.IsDefined(typeof(MultilineAttribute), true);
                ImageValue = typeof(Sprite).IsAssignableFrom(type) || typeof(Texture).IsAssignableFrom(type);
                ColorValue = type == typeof(Color) || type == typeof(Color32);
                Alignable = type == typeof(string) || type == typeof(char)
                    || type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
                    || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)
                    || type == typeof(float) || type == typeof(double);
                Supported = type.IsEnum || type == typeof(string) || type == typeof(bool) || type == typeof(char)
                    || type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
                    || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)
                    || type == typeof(float) || type == typeof(double) || typeof(UnityEngine.Object).IsAssignableFrom(type)
                    || ColorValue || type == typeof(Vector2) || type == typeof(Vector3) || type == typeof(Vector4)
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

        internal sealed class SimpleColorPreview : VisualElement
        {
            internal Color Value { get; private set; }

            internal SimpleColorPreview()
            {
                AddToClassList("acmp-table-color-preview");
                generateVisualContent += DrawColor;
            }

            internal void SetColor(Color color)
            {
                if (Value.Equals(color)) return;
                Value = color;
                MarkDirtyRepaint();
            }

            private void DrawColor(MeshGenerationContext context)
            {
                var rect = contentRect;
                if (rect.width <= 0 || rect.height <= 0) return;
                var painter = context.painter2D;
                if (Value.a < 1)
                {
                    // A small checkerboard exposes alpha without textures or a ColorField.
                    const int tile = 8;
                    for (var y = 0; y < rect.height; y += tile)
                        for (var x = 0; x < rect.width; x += tile)
                            FillRect(painter, new Rect(rect.x + x, rect.y + y, Mathf.Min(tile, rect.width - x), Mathf.Min(tile, rect.height - y)),
                                (x / tile + y / tile) % 2 == 0 ? new Color(0.8f, 0.8f, 0.8f) : new Color(0.6f, 0.6f, 0.6f));
                }
                FillRect(painter, rect, new Color(Mathf.Clamp01(Value.r), Mathf.Clamp01(Value.g), Mathf.Clamp01(Value.b), Mathf.Clamp01(Value.a)));
            }

            private static void FillRect(Painter2D painter, Rect rect, Color color)
            {
                painter.fillColor = color;
                painter.BeginPath();
                painter.MoveTo(new Vector2(rect.xMin, rect.yMin));
                painter.LineTo(new Vector2(rect.xMax, rect.yMin));
                painter.LineTo(new Vector2(rect.xMax, rect.yMax));
                painter.LineTo(new Vector2(rect.xMin, rect.yMax));
                painter.ClosePath(); painter.Fill();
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
