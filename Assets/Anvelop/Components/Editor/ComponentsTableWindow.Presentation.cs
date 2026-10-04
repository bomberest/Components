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
        private int _textureSize = 100;
        private static readonly int[] TextureSizes = { 0, 20, 30, 40, 60, 80, 100, 120, 160, 200 };
        private readonly System.Collections.Generic.HashSet<string> _textureColumns = new System.Collections.Generic.HashSet<string>();
        private SliderInt _zoomSlider;
        private SliderInt _textureSizeSlider;
        private VisualElement _textureSizeControl;
        private VisualElement _tableZoomControl;
        private bool _showTableZoomSlider = true;
        private bool _showTextureSizeSlider = true;
        private bool _highlightSystemComponents = true;
        private float TableScale => _tableZoom / 100f;
        private TextAnchor TableTextAlignment => _cellAlignment == CellAlignment.Center ? TextAnchor.MiddleCenter
            : _cellAlignment == CellAlignment.Right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        internal static string TableZoomPreferenceKey => ViewsPreferenceKey + ".Zoom";
        internal static string CellAlignmentPreferenceKey => ViewsPreferenceKey + ".Alignment";
        internal static string TextureSizePreferenceKey => ViewsPreferenceKey + ".TextureSize";
        internal static string TextureSizeSliderPreferenceKey => ViewsPreferenceKey + ".TextureSizeSlider";
        internal static string TableZoomSliderPreferenceKey => ViewsPreferenceKey + ".ZoomSlider";
        internal static string SystemHighlightsPreferenceKey => ViewsPreferenceKey + ".SystemHighlights";

        private void LoadTablePresentation()
        {
            _tableZoom = Mathf.Clamp(EditorPrefs.GetInt(TableZoomPreferenceKey, 100), MinimumTableZoom, MaximumTableZoom);
            _cellAlignment = (CellAlignment)Mathf.Clamp(EditorPrefs.GetInt(CellAlignmentPreferenceKey, 0), 0, 2);
            var textureSize = EditorPrefs.GetInt(TextureSizePreferenceKey, 100);
            _textureSize = TextureSizes.Contains(textureSize) ? textureSize : 100;
            _showTextureSizeSlider = EditorPrefs.GetBool(TextureSizeSliderPreferenceKey, true);
            _showTableZoomSlider = EditorPrefs.GetBool(TableZoomSliderPreferenceKey, true);
            _highlightSystemComponents = EditorPrefs.GetBool(SystemHighlightsPreferenceKey, true);
        }

        private VisualElement CreatePresentationSlider(string name, string title, SliderInt slider,
            Action<int> step, string resetName, string resetText, Action reset, out Button valueButton)
        {
            var control = new VisualElement { name = name }; control.AddToClassList("acmp-table-zoom");
            var caption = new Label(title); caption.AddToClassList("acmp-table-scale-title"); control.Add(caption);
            control.Add(new Button(() => step(-1)) { text = "−", name = name + "Out", tooltip = "Decrease " + title.ToLowerInvariant() });
            var track = new VisualElement(); track.AddToClassList("acmp-table-zoom-slider");
            track.Add(slider); control.Add(track);
            control.Add(new Button(() => step(1)) { text = "+", name = name + "In", tooltip = "Increase " + title.ToLowerInvariant() });
            valueButton = new Button(reset) { name = resetName, text = resetText };
            valueButton.AddToClassList("acmp-table-zoom-reset"); control.Add(valueButton);
            return control;
        }

        private void ConfigureTableZoom(VisualElement statusBar)
        {
            _zoomSlider = new SliderInt(MinimumTableZoom, MaximumTableZoom) { value = _tableZoom, name = "tableZoomSlider", tooltip = "Table zoom (80–120%) · Ctrl/Cmd + mouse wheel" };
            _zoomSlider.RegisterValueChangedCallback(evt => SetTableZoom(Mathf.RoundToInt(evt.newValue / 5f) * 5));
            _zoomSlider.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.LeftArrow && evt.keyCode != KeyCode.RightArrow) return;
                SetTableZoom(_tableZoom + (evt.keyCode == KeyCode.RightArrow ? 5 : -5));
                evt.StopPropagation(); evt.PreventDefault();
            }, TrickleDown.TrickleDown);
            _tableZoomControl = CreatePresentationSlider("tableZoom", "Zoom", _zoomSlider,
                step => SetTableZoom(_tableZoom + step * 10), "tableZoomReset", "100%", () => SetTableZoom(100), out var reset);
            reset.tooltip = "Reset table zoom to 100%";
            _tableZoomControl.style.display = _showTableZoomSlider ? DisplayStyle.Flex : DisplayStyle.None;
            statusBar.Add(_tableZoomControl);
        }

        private void ConfigureTextureSizeSlider(VisualElement statusBar)
        {
            // Each step uses one of the same sizes offered in View, including text-only at 0.
            _textureSizeSlider = new SliderInt(0, TextureSizes.Length - 1)
            {
                name = "tableTextureSizeSlider", value = Array.IndexOf(TextureSizes, _textureSize),
                tooltip = $"Texture size: {_textureSize} px · 0 px displays names instead of previews"
            };
            _textureSizeSlider.RegisterValueChangedCallback(evt => SetTextureSize(TextureSizes[evt.newValue]));
            _textureSizeControl = CreatePresentationSlider("tableTextureSize", "Textures", _textureSizeSlider,
                step => SetTextureSize(TextureSizes[Mathf.Clamp(Array.IndexOf(TextureSizes, _textureSize) + step, 0, TextureSizes.Length - 1)]),
                "tableTextureSizeReset", "0 px", () => SetTextureSize(0), out var reset);
            reset.tooltip = "Reset texture size to 0 px · display names instead of previews";
            _textureSizeControl.style.display = _showTextureSizeSlider ? DisplayStyle.Flex : DisplayStyle.None;
            statusBar.Add(_textureSizeControl);
        }

        private void SetTableZoomSliderVisible(bool visible)
        {
            _showTableZoomSlider = visible;
            EditorPrefs.SetBool(TableZoomSliderPreferenceKey, visible);
            if (_tableZoomControl != null) _tableZoomControl.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void SetTextureSizeSliderVisible(bool visible)
        {
            _showTextureSizeSlider = visible;
            EditorPrefs.SetBool(TextureSizeSliderPreferenceKey, visible);
            if (_textureSizeControl != null) _textureSizeControl.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void SetTableZoom(int percent)
        {
            percent = Mathf.Clamp(percent, MinimumTableZoom, MaximumTableZoom);
            _zoomSlider?.SetValueWithoutNotify(percent);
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

        private void SetTextureSize(int size)
        {
            if (!TextureSizes.Contains(size)) return;
            _textureSizeSlider?.SetValueWithoutNotify(Array.IndexOf(TextureSizes, size));
            if (_textureSizeSlider != null) _textureSizeSlider.tooltip = $"Texture size: {size} px · 0 px displays names instead of previews";
            if (_textureSize == size) return;
            FinishViewEditing(false); CancelRowDrag();
            var contentModeChanged = (_textureSize == 0) != (size == 0);
            var previousHeight = _table.fixedItemHeight;
            _textureSize = size; EditorPrefs.SetInt(TextureSizePreferenceKey, size);
            ApplyTablePresentation();
            // Text-only and image cells use different controls, even when row height stays equal.
            if (contentModeChanged && Mathf.Approximately(previousHeight, _table.fixedItemHeight))
            {
                _table.Rebuild(); UpdatePinnedNames();
            }
            QueueViewSave();
        }

        private void UpdateTableRowHeight(bool rebuild = true)
        {
            if (_table == null) return;
            var images = _textureSize > 0 && _table.columns.Any(column => column.visible && _textureColumns.Contains(column.name));
            var height = Mathf.Max(28, images ? _textureSize + (_simpleView ? 5 : 25) : 28) * TableScale;
            if (Mathf.Approximately(_table.fixedItemHeight, height)) return;
            _table.fixedItemHeight = height;
            if (rebuild && !_suppressCellBinding) _table.Rebuild();
        }

        private void ApplyTablePresentation()
        {
            if (_table == null || _pinGrid == null) return;
            _pinGrid.style.fontSize = 12 * TableScale;
            _pinGrid.style.unityTextAlign = TextAnchor.MiddleLeft;
            UpdateTableRowHeight();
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
            _zoomSlider?.SetValueWithoutNotify(_tableZoom);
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
            // The grid resets native field heights for zooming. Restore the minimum
            // on both the field and its input so curve/gradient previews cannot collapse.
            foreach (var control in cell.Query<VisualElement>(className: "unity-base-field").ToList())
                control.style.minHeight = 18 * TableScale;
            foreach (var input in cell.Query<VisualElement>(className: "unity-base-field__input").ToList())
                input.style.minHeight = 18 * TableScale;
            var color = cell.Q<SimpleColorPreview>(); if (color != null) color.style.height = 18 * TableScale;
            var texturePreview = cell.Q<Image>("texturePreview");
            StyleTextureElement(cell.Q<Image>("cellPreview"), _textureSize);
            var texturePicker = cell.Q("texturePicker");
            if (texturePicker != null)
            {
                texturePicker.style.height = (_simpleView || _textureSize == 0 ? 20 : _textureSize + 20) * TableScale;
                texturePicker.style.alignSelf = Align.Stretch; texturePicker.style.flexShrink = 0;
            }
            if (texturePreview != null)
            {
                StyleTextureElement(texturePreview, _textureSize);
                texturePreview.style.display = _simpleView ? DisplayStyle.None : DisplayStyle.Flex;
            }
            var shared = cell.Q<Button>("sharedSourcePicker");
            if (shared != null)
            {
                shared.style.width = 18 * TableScale; shared.style.fontSize = 10 * TableScale;
                shared.style.height = 18 * TableScale; shared.style.right = 4 * TableScale;
                shared.style.top = Length.Percent(50); shared.style.bottom = StyleKeyword.Auto;
                shared.style.translate = new Translate(0, Length.Percent(-50));
                shared.style.unityTextAlign = TextAnchor.MiddleCenter;
            }
            foreach (var check in cell.Query<VisualElement>(className: "unity-toggle__checkmark").ToList()) check.style.width = check.style.height = 14 * TableScale;
            foreach (var picker in cell.Query<VisualElement>(className: "unity-object-field__selector").ToList()) picker.style.width = 18 * TableScale;
        }

        private void StyleTextureElement(VisualElement image, int height)
        {
            if (image == null) return;
            image.style.width = _textureSize * TableScale; image.style.height = height * TableScale;
            image.style.maxWidth = Length.Percent(100); image.style.flexShrink = 0;
            image.style.alignSelf = _cellAlignment == CellAlignment.Center ? Align.Center
                : _cellAlignment == CellAlignment.Right ? Align.FlexEnd : Align.FlexStart;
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
            yield return new ComponentsTableExtensions.Command("View/Highlight system components", _ => SetSystemHighlights(!_highlightSystemComponents), null, 10, false, "appearance");
            yield return new ComponentsTableExtensions.Command("View/Zoom slider", _ => SetTableZoomSliderVisible(!_showTableZoomSlider), null, 100, false, "zoom");
            foreach (var percent in new[] { 80, 90, 100, 110, 120 })
                yield return new ComponentsTableExtensions.Command("View/Zoom/" + percent + "%", _ => SetTableZoom(percent), null, 30 + percent, false, "zoom");
            foreach (CellAlignment alignment in Enum.GetValues(typeof(CellAlignment)))
                yield return new ComponentsTableExtensions.Command("View/Cell alignment/" + alignment, _ => SetCellAlignment(alignment), null, 250 + (int)alignment, false, "alignment");
            yield return new ComponentsTableExtensions.Command("View/Texture size slider", _ => SetTextureSizeSliderVisible(!_showTextureSizeSlider), null, 290, false, "textures");
            foreach (var size in TextureSizes)
                yield return new ComponentsTableExtensions.Command("View/Texture size/" + size + " px", _ => SetTextureSize(size), null, 300 + size, false, "textures");
        }

        private bool TablePresentationCommandChecked(string path) => path == "View/Zoom/" + _tableZoom + "%" || path == "View/Cell alignment/" + _cellAlignment
            || path == "View/Texture size/" + _textureSize + " px"
            || path == "View/Texture size slider" && _showTextureSizeSlider
            || path == "View/Zoom slider" && _showTableZoomSlider
            || path == "View/Highlight system components" && _highlightSystemComponents;

        private void SetSystemHighlights(bool enabled)
        {
            _highlightSystemComponents = enabled;
            EditorPrefs.SetBool(SystemHighlightsPreferenceKey, enabled);
            rootVisualElement.EnableInClassList("acmp-hide-system-highlights", !enabled);
        }
    }
}
