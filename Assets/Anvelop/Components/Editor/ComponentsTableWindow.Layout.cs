using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        [SerializeField] private List<string> _pinnedColumnKeys = new List<string>();
        private List<string> _displayColumnKeys = new List<string>();
        private VisualElement _pinGrid;
        private readonly Dictionary<string, PinnedColumnView> _pinnedColumns = new Dictionary<string, PinnedColumnView>();

        private sealed class PinnedColumnView
        {
            internal VisualElement Rows;
            internal VisualElement Header;
            internal readonly Dictionary<VisualElement, VisualElement> Cells = new Dictionary<VisualElement, VisualElement>();
        }

        private bool IsColumnPinned(string key) => key == "asset" ? _pinAssetNames : _pinnedColumnKeys.Contains(key);
        private IEnumerable<Column> OrderedColumns() => _table.columns.OrderBy(column => _displayColumnKeys.IndexOf(column.name));

        private void SetInspectorVisible(bool visible)
        {
            _showInspector = visible;
            if (visible) _split.UnCollapse(); else _split.CollapseChild(1);
            _inspectorToggle.text = visible ? "›" : "‹";
            _inspectorToggle.tooltip = visible ? "Hide Inspector" : "Show Inspector · edit selected assets";
            _inspectorToggle.EnableInClassList("acmp-inspector-open", visible);
            if (_inspectorToggle.childCount == 0)
            {
                var label = new Label("Inspector") { pickingMode = PickingMode.Ignore };
                label.AddToClassList("acmp-inspector-rail-label");
                _inspectorToggle.Add(label);
            }
            ShowDetails(); QueueGroupLayout();
        }

        private void ShowTableHelp()
        {
            EditorUtility.DisplayDialog("Table controls",
                "SELECTION\nClick a cell to select it. Shift-click or drag selects a range. Ctrl / Cmd-click adds or removes cells. Click a field header to select its column. Use Select for asset rows. Double-click an asset name to open that asset alone in the Inspector pane.\n\n" +
                "FILTER\nWords match the asset name or path, and every word must match. Value conditions compare component fields: amount > 20, ammo.amount <= 3, title ~ gun, prefab = Gun. Operators are = != > >= < <= for values and ~ / !~ for text that contains or excludes. Put the component name in front when several components share a field name, and quote values that contain spaces. Suggestions appear while typing: Up / Down picks one, Enter or Tab completes it and Escape closes the list.\n\n" +
                "EDITING\nClick a selected cell again, double-click, or press F2 to edit. Enter focuses the common-value bar. Arrows / Tab move between cells; Escape clears selection. A shared cell has nothing to edit, so the same gesture opens its source in the Inspector pane.\n\n" +
                "CLIPBOARD\nCtrl / Cmd+C and V copy and paste. Add Shift to copy a component link or open Paste Special. Right-click a cell for more actions. Export copies the selected rows, or every visible row when nothing is selected, as tab-separated text for Excel, with a header and every value written with ToString.\n\n" +
                "LAYOUT\nUse the pin in any header to keep that column on the left. Shift + mouse wheel or a horizontal trackpad gesture scrolls columns. The right-hand Inspector tab opens the selection editor; drag its divider to resize. Its Row inspector tab edits the selected assets, and the Shared Inspector tab inspects the source of a shared component: double-click a shared cell to open the pane on that source, or use Sharing / Open source. A single click on a cell keeps the row selection and only points the pane at that component; the tab, Edit… and the Open source commands open the pane as well. The cell button instead opens Choose Shared Source, which lists the Components Assets and marks whether each one owns the component.", "Got it");
        }

        private VisualElement CreateColumnHeader(string key, string title, Type type, string path, bool complex)
        {
            var header = new VisualElement { name = "header:" + key };
            header.AddToClassList("acmp-field-header");
            header.tooltip = type == null ? title : ObjectNames.NicifyVariableName(type.Name) + " · " + title;
            var label = new Label(title); label.AddToClassList("acmp-column-title"); header.Add(label);
            var pin = new Button(() => rootVisualElement.schedule.Execute(() => ToggleColumnPin(key))) { name = "pin:" + key };
            pin.AddToClassList("acmp-column-pin");
            pin.EnableInClassList("acmp-column-pinned", IsColumnPinned(key));
            pin.tooltip = (IsColumnPinned(key) ? "Unpin " : "Pin ") + title + " column";
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("acmp-pin-icon");
            icon.generateVisualContent += context =>
            {
                var painter = context.painter2D;
                painter.strokeColor = pin.resolvedStyle.color; painter.fillColor = pin.resolvedStyle.color; painter.lineWidth = 1.3f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(4, 2)); painter.LineTo(new Vector2(12, 2));
                painter.LineTo(new Vector2(10, 4)); painter.LineTo(new Vector2(10, 8));
                painter.LineTo(new Vector2(13, 10)); painter.LineTo(new Vector2(3, 10));
                painter.LineTo(new Vector2(6, 8)); painter.LineTo(new Vector2(6, 4)); painter.ClosePath();
                if (IsColumnPinned(key)) painter.Fill(); else painter.Stroke();
                painter.BeginPath(); painter.MoveTo(new Vector2(8, 10)); painter.LineTo(new Vector2(8, 15)); painter.Stroke();
            };
            pin.Add(icon); header.Add(pin);
            header.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                var column = header.parent;
                while (column != null && !column.ClassListContains("unity-multi-column-header__column")) column = column.parent;
                if (column != null)
                {
                    column.UnregisterCallback<GeometryChangedEvent>(GroupColumnGeometryChanged);
                    column.RegisterCallback<GeometryChangedEvent>(GroupColumnGeometryChanged);
                }
                QueueGroupLayout();
            });
            header.RegisterCallback<DetachFromPanelEvent>(_ => QueueGroupLayout());
            header.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.target is VisualElement target && (target == pin || pin.Contains(target))) return;
                if (evt.button != 0 || complex) return;
                if (key == "asset") { SetSelection(_visible); _table.Focus(); }
                else if (type != null) SelectColumn(type, path, evt.ctrlKey || evt.commandKey);
                evt.StopPropagation();
            });
            return header;
        }

        private void AddPinnedResizeHandle(VisualElement header, string key)
        {
            var handle = new VisualElement { name = "resize:" + key };
            handle.AddToClassList("acmp-pinned-resize"); header.Add(handle);
            float startX = 0, startWidth = 0;
            handle.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0) return;
                startX = evt.position.x;
                startWidth = _table.columns.First(column => column.name == key).width.value;
                handle.CapturePointer(evt.pointerId); evt.StopPropagation();
            });
            handle.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (!handle.HasPointerCapture(evt.pointerId)) return;
                var column = _table.columns.First(item => item.name == key);
                column.width = Mathf.Clamp(startWidth + evt.position.x - startX, column.minWidth.value, column.maxWidth.value);
                QueueGroupLayout(); evt.StopPropagation();
            });
            handle.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (!handle.HasPointerCapture(evt.pointerId)) return;
                handle.ReleasePointer(evt.pointerId); evt.StopPropagation();
            });
        }

        private void ToggleColumnPin(string key)
        {
            if (key == "asset") _pinAssetNames = !_pinAssetNames;
            else if (!_pinnedColumnKeys.Remove(key)) _pinnedColumnKeys.Add(key);
            RefreshColumnPins();
        }

        private void ClearColumnPins()
        {
            _pinAssetNames = false; _pinnedColumnKeys.Clear(); RefreshColumnPins();
        }

        private void RefreshColumnPins()
        {
            ClearPinnedColumnViews(); OrderPinnedColumns(); _table.Rebuild();
            foreach (var pin in rootVisualElement.Query<Button>(className: "acmp-column-pin").ToList())
            {
                var key = pin.name.Substring(4);
                pin.EnableInClassList("acmp-column-pinned", IsColumnPinned(key));
                pin.tooltip = (IsColumnPinned(key) ? "Unpin " : "Pin ") + _table.columns.First(column => column.name == key).title + " column";
                pin.Q<VisualElement>(className: "acmp-pin-icon")?.MarkDirtyRepaint();
            }
            UpdatePinnedNames(); QueueGroupLayout();
        }

        private void OrderPinnedColumns()
        {
            var desired = _table.columns.OrderBy(column => IsColumnPinned(column.name) ? 0 : 1).Select(column => column.name).ToList();
            for (var index = 0; index < desired.Count; index++)
            {
                var from = _displayColumnKeys.IndexOf(desired[index]);
                if (from == index || from < 0) continue;
                _table.columns.ReorderDisplay(from, index);
                _displayColumnKeys.RemoveAt(from); _displayColumnKeys.Insert(index, desired[index]);
            }
        }

        private float PinnedWidth() => _table.Q<ScrollView>().scrollOffset.x <= 0 ? 0 :
            OrderedColumns().Where(column => column.visible && IsColumnPinned(column.name)).Sum(column => column.width.value);

        private void AddPinnedCell(VisualElement original, Type type, string path, bool complex, Object owner)
        {
            var key = type.FullName + ":" + path;
            if (!IsColumnPinned(key)) return;
            if (!_pinnedColumns.TryGetValue(key, out var view))
            {
                var column = _table.columns.First(item => item.name == key);
                view = new PinnedColumnView { Rows = new VisualElement { name = "pinned:" + key }, Header = new VisualElement() };
                view.Rows.RegisterCallback<WheelEvent>(evt =>
                {
                    using (var forwarded = WheelEvent.GetPooled(evt))
                    { forwarded.target = _table.Q<ScrollView>().contentViewport; _table.Q<ScrollView>().contentViewport.SendEvent(forwarded); }
                    evt.StopPropagation();
                });
                view.Rows.AddToClassList("acmp-pinned-column"); view.Header.AddToClassList("acmp-pinned-column-header");
                var group = new Label(ObjectNames.NicifyVariableName(type.Name)); group.AddToClassList("acmp-pinned-group");
                view.Header.Add(group);
                view.Header.Add(CreateColumnHeader(key, column.title.Split(new[] { " · " }, StringSplitOptions.None).Last(), type, path, complex));
                AddPinnedResizeHandle(view.Header, key);
                _pinnedColumns.Add(key, view); _pinGrid.Add(view.Rows); _pinGrid.Add(view.Header);
            }
            var copy = new VisualElement(); copy.AddToClassList("acmp-table-cell"); copy.AddToClassList("acmp-pinned-cell");
            copy.EnableInClassList("acmp-table-row-alternate", _visible.IndexOf(owner) % 2 != 0);
            var binding = new CellBinding(this, copy, owner, type, path, complex);
            copy.userData = binding; _cells.Add(binding); view.Cells.Add(original, copy); view.Rows.Add(copy);
            original.RegisterCallback<GeometryChangedEvent>(GroupColumnGeometryChanged);
            QueueGroupLayout();
        }

        private void RemovePinnedCell(VisualElement original)
        {
            foreach (var view in _pinnedColumns.Values)
                if (view.Cells.TryGetValue(original, out var copy))
                {
                    original.UnregisterCallback<GeometryChangedEvent>(GroupColumnGeometryChanged);
                    if (copy.userData is CellBinding binding) { _cells.Remove(binding); binding.Dispose(); }
                    copy.RemoveFromHierarchy(); view.Cells.Remove(original); break;
                }
        }

        private void ClearPinnedColumnViews()
        {
            foreach (var view in _pinnedColumns.Values)
            {
                foreach (var pair in view.Cells)
                {
                    pair.Key.UnregisterCallback<GeometryChangedEvent>(GroupColumnGeometryChanged);
                    if (pair.Value.userData is CellBinding binding) { _cells.Remove(binding); binding.Dispose(); }
                }
                view.Rows.RemoveFromHierarchy(); view.Header.RemoveFromHierarchy();
            }
            _pinnedColumns.Clear();
        }

        private static Color HeaderBackground(VisualElement element)
        {
            if (element == null) return Color.clear;
            var foreground = element.resolvedStyle.backgroundColor;
            if (foreground.a >= 1) return foreground;
            var background = HeaderBackground(element.parent);
            return new Color(foreground.r * foreground.a + background.r * (1 - foreground.a),
                foreground.g * foreground.a + background.g * (1 - foreground.a),
                foreground.b * foreground.a + background.b * (1 - foreground.a),
                foreground.a + background.a * (1 - foreground.a));
        }

        private void AlignPinnedHeader(VisualElement pinned, VisualElement native)
        {
            var source = native?.Q<VisualElement>(className: "acmp-field-header");
            var target = pinned.Q<VisualElement>(className: "acmp-field-header");
            if (source == null || target == null) return;
            target.style.position = Position.Absolute;
            target.style.top = source.worldBound.yMin - _pinGrid.worldBound.yMin;
            target.style.left = source.worldBound.xMin - native.worldBound.xMin;
            target.style.width = source.worldBound.width; target.style.height = source.worldBound.height;
            target.style.backgroundColor = HeaderBackground(native);
            var group = pinned.Q<Label>(className: "acmp-pinned-group");
            if (group != null && _columnFields.TryGetValue(native.name, out var field))
            {
                var original = _groupLabels[field.ComponentType];
                group.style.backgroundColor = HeaderBackground(original);
            }
        }

        private void UpdatePinnedColumns()
        {
            if (_pinGrid == null || _table == null) return;
            var scroll = _table.Q<ScrollView>(); var viewport = scroll.contentViewport.worldBound;
            var origin = _pinGrid.WorldToLocal(viewport.position);
            float left = _pinAssetNames && _table.columns.Any(column => column.name == "asset" && column.visible) ? _pinnedHeader.resolvedStyle.width : 0;
            foreach (var column in OrderedColumns().Where(column => column.name != "asset" && IsColumnPinned(column.name)))
            {
                if (!_pinnedColumns.TryGetValue(column.name, out var view)) continue;
                var show = column.visible && scroll.scrollOffset.x > 0 && left < viewport.width;
                view.Rows.EnableInClassList("acmp-hidden", !show); view.Header.EnableInClassList("acmp-hidden", !show);
                if (!show) continue;
                var width = Mathf.Min(column.width.value, viewport.width - left);
                view.Rows.style.left = origin.x + left; view.Rows.style.top = origin.y;
                view.Rows.style.width = width; view.Rows.style.height = viewport.height;
                view.Header.style.left = origin.x + left; view.Header.style.top = 0;
                view.Header.style.width = width; view.Header.style.height = origin.y;
                var nativeHeader = _table.Query<VisualElement>(className: "unity-multi-column-header__column").ToList()
                    .FirstOrDefault(header => header.name == column.name);
                AlignPinnedHeader(view.Header, nativeHeader);
                foreach (var pair in view.Cells)
                {
                    var bounds = pair.Key.worldBound;
                    var visible = pair.Key.panel != null && bounds.yMax > viewport.yMin && bounds.yMin < viewport.yMax;
                    pair.Value.EnableInClassList("acmp-hidden", !visible);
                    if (!visible) continue;
                    pair.Value.EnableInClassList("acmp-table-row-selected", pair.Key.userData is CellBinding binding && _selected.Contains(binding.Target.Owner));
                    pair.Value.style.top = bounds.yMin - viewport.yMin; pair.Value.style.height = bounds.height;
                }
                left += column.width.value;
            }
        }
    }
}
