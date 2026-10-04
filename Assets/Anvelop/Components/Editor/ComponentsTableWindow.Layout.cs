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

        private void ColumnVisibilityMenu(ContextualMenuPopulateEvent evt, Column column)
        {
            var resize = evt.menu.MenuItems().OfType<DropdownMenuAction>().FirstOrDefault(action => action.name == "Resize To Fit");
            var anchor = new Rect(evt.mousePosition, Vector2.zero);
            evt.menu.MenuItems().Clear(); evt.StopPropagation(); evt.PreventDefault();
            rootVisualElement.schedule.Execute(() => ShowColumnVisibilityPopup(anchor, resize));
        }

        private void ShowColumnVisibilityPopup(Rect anchor, DropdownMenuAction resize = null) =>
            UnityEditor.PopupWindow.Show(anchor, new ColumnVisibilityPopup(this, resize));

        private sealed class ColumnVisibilityPopup : PopupWindowContent
        {
            private readonly ComponentsTableWindow _owner;
            private readonly MultiColumnListView _table;
            private readonly DropdownMenuAction _resize;
            internal ColumnVisibilityPopup(ComponentsTableWindow owner, DropdownMenuAction resize)
            { _owner = owner; _table = owner._table; _resize = resize; }
            public override Vector2 GetWindowSize() => new Vector2(320, Mathf.Clamp(_table.columns.Count * 24 + 60, 140, 420));
            public override void OnGUI(Rect rect) { }
            public override void OnOpen()
            {
                var root = editorWindow.rootVisualElement;
                ComponentsTableThemes.Apply(root); root.AddToClassList("acmp-column-popup"); root.name = "columnVisibilityPopup";
                root.Add(ComponentsEditorUI.Text("Visible columns", "acmp-section-title"));
                var list = new ScrollView(ScrollViewMode.Vertical); list.AddToClassList("acmp-column-popup-list"); root.Add(list);
                foreach (var column in _owner.OrderedColumns())
                {
                    var toggle = new Toggle { name = "columnVisibility:" + column.name, text = column.title, value = column.visible, tooltip = column.title };
                    toggle.AddToClassList("acmp-column-popup-item");
                    toggle.SetEnabled(column.optional && _table.columns.primaryColumnName != column.name);
                    toggle.RegisterValueChangedCallback(evt =>
                    {
                        if (_owner == null || _owner._table != _table || !_table.columns.Contains(column)) { editorWindow.Close(); return; }
                        column.visible = evt.newValue;
                        _owner.UpdateTableRowHeight();
                        _owner.PruneCellSelection(); _owner.UpdateSummary(); _owner.ShowDetails();
                        _owner.UpdatePinnedNames(); _owner.QueueGroupLayout(); _owner.QueueViewSave();
                    });
                    list.Add(toggle);
                }
                var actions = new VisualElement(); actions.AddToClassList("acmp-column-popup-actions");
                if (_resize != null)
                {
                    var resize = ComponentsEditorUI.Button("Resize to fit", () => _resize.Execute());
                    resize.SetEnabled(_table.columns.Any(column => column.visible) &&
                        (_table.columns.stretchMode != Columns.StretchMode.GrowAndFill || !_table.columns.Any(column => column.visible && column.stretchable)));
                    actions.Add(resize);
                }
                var done = ComponentsEditorUI.Button("Done", () => editorWindow.Close()); done.name = "closeColumnVisibility"; actions.Add(done); root.Add(actions);
                root.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode != KeyCode.Escape) return;
                    editorWindow.Close(); evt.StopPropagation(); evt.PreventDefault();
                });
                list.schedule.Execute(() => list.Q<Toggle>()?.Focus());
            }
        }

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

        private void ShowTableHelp() => ComponentsTableHelpWindow.Open();

        private VisualElement CreateColumnHeader(string key, string title, Type type, string path, bool complex)
        {
            var header = new VisualElement { name = "header:" + key };
            header.AddToClassList("acmp-field-header");
            UpdateSystemOutline(header, type);
            header.tooltip = type == null ? title : ObjectNames.NicifyVariableName(type.Name) + " · " + title;
            var label = new Label(title); label.AddToClassList("acmp-column-title"); header.Add(label);
            var sort = new Button(() => rootVisualElement.schedule.Execute(() => ChangeSort(key))) { name = "sort:" + key, userData = key };
            sort.AddToClassList("acmp-column-sort");
            UpdateSortButton(sort, key, header.tooltip);
            header.Add(sort);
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
            StyleTableHeader(header);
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
                if (evt.target is VisualElement target && (target == pin || pin.Contains(target) || target == sort || sort.Contains(target))) return;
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
            QueueViewSave();
        }

        private void OrderPinnedColumns()
        {
            // Display order includes temporary pin moves; the column collection retains the original order.
            var desired = _table.columns.OrderBy(column => IsColumnPinned(column.name) ? 0 : 1).Select(column => column.name).ToList();
            for (var index = 0; index < desired.Count; index++)
            {
                var from = _displayColumnKeys.IndexOf(desired[index]);
                if (from == index || from < 0) continue;
                _table.columns.ReorderDisplay(from, index);
                _displayColumnKeys.RemoveAt(from); _displayColumnKeys.Insert(index, desired[index]);
            }
        }

        private float PinnedWidth() => OrderedColumns().Where(column => column.visible && IsColumnPinned(column.name)).Sum(column => column.width.value);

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
                UpdateSystemOutline(group, type);
                group.style.height = 27 * TableScale;
                group.style.fontSize = 12 * TableScale;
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
            float left = _pinAssetNames && _table.columns.Any(column => column.name == "asset" && column.visible) ? _pinnedHeader.style.width.value.value : 0;
            foreach (var column in OrderedColumns().Where(column => column.name != "asset" && IsColumnPinned(column.name)))
            {
                if (!_pinnedColumns.TryGetValue(column.name, out var view)) continue;
                var show = column.visible && left < viewport.width;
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
                    pair.Value.style.width = bounds.width; pair.Value.style.right = StyleKeyword.Auto;
                    pair.Value.style.top = bounds.yMin - viewport.yMin; pair.Value.style.height = bounds.height;
                }
                left += column.width.value;
            }
        }
    }
}
