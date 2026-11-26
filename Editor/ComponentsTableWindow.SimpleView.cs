using System;
using System.Globalization;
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
            _data.ClearRowCache();
            // Changing presentation releases native editors, including pooled ones,
            // while selection addresses and column/pin preferences stay in the window.
            ReleaseCells();
            UpdateTableRowHeight(false);
            _table.Rebuild();
            UpdateCellSelection();
            QueueGroupLayout();
        }

        private IComponent SimpleComponent(UnityEngine.Object owner, Type type) => _data.GetRaw(owner, type, _containerPath);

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
