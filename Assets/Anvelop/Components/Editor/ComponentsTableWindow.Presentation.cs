using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        private enum CellAlignment { Left, Center, Right }
        private const int MinimumTableZoom = 80, MaximumTableZoom = 120;
        private int _tableZoom = 100;
        private CellAlignment _cellAlignment;
        private SliderInt _zoomSlider;
        private IntegerField _zoomPercent;
        private float TableScale => _tableZoom / 100f;
        private TextAnchor TableTextAlignment => _cellAlignment == CellAlignment.Center ? TextAnchor.MiddleCenter
            : _cellAlignment == CellAlignment.Right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        internal static string TableZoomPreferenceKey => ViewsPreferenceKey + ".Zoom";
        internal static string CellAlignmentPreferenceKey => ViewsPreferenceKey + ".Alignment";

        private void LoadTablePresentation()
        {
            _tableZoom = Mathf.Clamp(EditorPrefs.GetInt(TableZoomPreferenceKey, 100), MinimumTableZoom, MaximumTableZoom);
            _cellAlignment = (CellAlignment)Mathf.Clamp(EditorPrefs.GetInt(CellAlignmentPreferenceKey, 0), 0, 2);
        }

        private void ConfigureTableZoom(VisualElement statusBar)
        {
            var zoom = new VisualElement { name = "tableZoom" }; zoom.AddToClassList("acmp-table-zoom");
            var minus = new Button(() => SetTableZoom(_tableZoom - 10)) { text = "−", name = "tableZoomOut", tooltip = "Zoom out" };
            zoom.Add(minus);
            var sliderControl = new VisualElement(); sliderControl.AddToClassList("acmp-table-zoom-slider");
            _zoomSlider = new SliderInt(MinimumTableZoom, MaximumTableZoom) { value = _tableZoom, name = "tableZoomSlider", tooltip = "Table zoom (80–120%) · Ctrl/Cmd + mouse wheel" };
            _zoomSlider.RegisterValueChangedCallback(evt => SetTableZoom(Mathf.RoundToInt(evt.newValue / 5f) * 5));
            _zoomSlider.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.LeftArrow && evt.keyCode != KeyCode.RightArrow) return;
                SetTableZoom(_tableZoom + (evt.keyCode == KeyCode.RightArrow ? 5 : -5));
                evt.StopPropagation(); evt.PreventDefault();
            }, TrickleDown.TrickleDown);
            sliderControl.Add(_zoomSlider); zoom.Add(sliderControl);
            var reset = new Button(() => SetTableZoom(100)) { text = "100%", name = "tableZoomReset", tooltip = "Reset table zoom to 100%" };
            reset.AddToClassList("acmp-table-zoom-reset");
            var plus = new Button(() => SetTableZoom(_tableZoom + 10)) { text = "+", name = "tableZoomIn", tooltip = "Zoom in" }; zoom.Add(plus);
            zoom.Add(reset);
            _zoomPercent = new IntegerField { value = _tableZoom, isDelayed = true, name = "tableZoomPercent", tooltip = "Table zoom (80–120%) · 100% is the default size" };
            _zoomPercent.RegisterValueChangedCallback(evt => SetTableZoom(evt.newValue)); zoom.Add(_zoomPercent); zoom.Add(new Label("%"));
            statusBar.Add(zoom);
        }

        private void SetTableZoom(int percent)
        {
            percent = Mathf.Clamp(percent, MinimumTableZoom, MaximumTableZoom);
            _zoomPercent?.SetValueWithoutNotify(percent); _zoomSlider?.SetValueWithoutNotify(percent);
            if (_tableZoom == percent || _table == null) return;
            FinishViewEditing(false); CancelRowDrag();
            var previous = TableScale; var scroll = _table.Q<ScrollView>(); var offset = scroll.scrollOffset / previous;
            _tableZoom = percent; EditorPrefs.SetInt(TableZoomPreferenceKey, percent);
            var ratio = TableScale / previous;
            foreach (var column in _table.columns)
            {
                var width = column.width.value * ratio;
                column.minWidth = column.minWidth.value * ratio;
                column.maxWidth = column.maxWidth.value * ratio;
                column.width = width;
            }
            ApplyTablePresentation();
            // Unity 2022 keeps the previous row geometry when refreshing existing
            // multi-column items. Recreate only the virtualized visuals on zoom.
            _table.Rebuild();
            rootVisualElement.schedule.Execute(() =>
            {
                if (_tableZoom != percent || scroll.panel == null) return;
                scroll.scrollOffset = offset * TableScale; UpdatePinnedNames(); QueueGroupLayout();
            }).ExecuteLater(30);
            QueueViewSave();
        }

        private void SetCellAlignment(CellAlignment alignment)
        {
            _cellAlignment = alignment; EditorPrefs.SetInt(CellAlignmentPreferenceKey, (int)alignment);
            ApplyTablePresentation();
        }

        private void ApplyTablePresentation()
        {
            if (_table == null || _pinGrid == null) return;
            _pinGrid.style.fontSize = 12 * TableScale;
            _pinGrid.style.unityTextAlign = TextAnchor.MiddleLeft;
            _table.fixedItemHeight = 28 * TableScale;
            _componentGroups.style.height = 27 * TableScale;
            var header = _table.Q<VisualElement>(className: "unity-multi-column-header");
            if (header != null) header.style.height = 26 * TableScale;
            foreach (var group in _pinGrid.Query<Label>(className: "acmp-pinned-group").ToList())
            { group.style.height = 27 * TableScale; group.style.fontSize = 12 * TableScale; }
            foreach (var group in _componentGroups.Query<Label>().ToList()) group.style.fontSize = 12 * TableScale;
            foreach (var fieldHeader in _pinGrid.Query<VisualElement>(className: "acmp-field-header").ToList()) StyleTableHeader(fieldHeader);
            foreach (var cell in _cells.ToArray()) cell.UpdatePresentation();
            foreach (var pair in _pinnedRows)
            {
                StyleAssetName(pair.Key); StyleAssetName(pair.Value);
            }
            _zoomSlider?.SetValueWithoutNotify(_tableZoom); _zoomPercent?.SetValueWithoutNotify(_tableZoom);
            UpdatePinnedNames(); QueueGroupLayout();
        }

        private void StyleTableCell(VisualElement cell, bool alignable)
        {
            cell.style.fontSize = 12 * TableScale;
            cell.style.unityTextAlign = alignable ? TableTextAlignment : TextAnchor.MiddleLeft;
            foreach (var text in cell.Query<TextElement>().ToList())
            {
                text.style.fontSize = 12 * TableScale;
                text.style.unityTextAlign = alignable && !(text is Button)
                    ? new StyleEnum<TextAnchor>(TableTextAlignment) : new StyleEnum<TextAnchor>(StyleKeyword.Null);
            }
            cell.style.paddingTop = cell.style.paddingBottom = 2 * TableScale;
            cell.style.paddingLeft = 6 * TableScale;
            cell.style.paddingRight = (cell.ClassListContains("acmp-table-cell-shared") ? 28 : 6) * TableScale;
            var color = cell.Q<SimpleColorPreview>(); if (color != null) color.style.height = 18 * TableScale;
            var shared = cell.Q<Button>("sharedSourcePicker");
            if (shared != null)
            {
                shared.style.width = 18 * TableScale; shared.style.fontSize = 10 * TableScale;
                shared.style.top = shared.style.bottom = shared.style.right = 4 * TableScale;
                shared.style.unityTextAlign = TextAnchor.MiddleCenter;
            }
            foreach (var check in cell.Query<VisualElement>(className: "unity-toggle__checkmark").ToList()) check.style.width = check.style.height = 14 * TableScale;
            foreach (var picker in cell.Query<VisualElement>(className: "unity-object-field__selector").ToList()) picker.style.width = 18 * TableScale;
        }

        private void StyleAssetName(Label label)
        {
            label.style.paddingLeft = label.style.paddingRight = 8 * TableScale;
            label.style.fontSize = 12 * TableScale; label.style.unityTextAlign = TextAnchor.MiddleLeft;
        }

        private void StyleTableHeader(VisualElement header)
        {
            header.style.paddingLeft = 6 * TableScale; header.style.paddingRight = 3 * TableScale;
            foreach (var text in header.Query<TextElement>().ToList()) text.style.fontSize = 12 * TableScale;
            foreach (var button in header.Children().OfType<Button>())
            {
                button.style.width = button.style.height = 22 * TableScale;
                if (button.ClassListContains("acmp-column-pin")) button.style.paddingTop = button.style.paddingBottom = 2 * TableScale;
            }
            var icon = header.Q<VisualElement>(className: "acmp-pin-icon");
            if (icon != null) icon.style.scale = new Scale(new Vector3(TableScale, TableScale, 1));
        }

        private System.Collections.Generic.IEnumerable<ComponentsTableExtensions.Command> TablePresentationCommands()
        {
            foreach (var percent in new[] { 80, 90, 100, 110, 120 })
                yield return new ComponentsTableExtensions.Command("View/Zoom/" + percent + "%", _ => SetTableZoom(percent), null, 30 + percent, false, "zoom");
            foreach (CellAlignment alignment in Enum.GetValues(typeof(CellAlignment)))
                yield return new ComponentsTableExtensions.Command("View/Cell alignment/" + alignment, _ => SetCellAlignment(alignment), null, 250 + (int)alignment, false, "alignment");
        }

        private bool TablePresentationCommandChecked(string path) => path == "View/Zoom/" + _tableZoom + "%" || path == "View/Cell alignment/" + _cellAlignment;
    }
}
