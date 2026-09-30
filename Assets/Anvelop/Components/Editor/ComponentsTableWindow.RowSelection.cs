using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        private Object _rowAnchor;
        private Object _rowDragAnchor;
        private Object[] _rowDragAdded;
        private Vector2 _rowDragStart, _rowDragPosition;
        private int _rowDragPointer = -1;
        private bool _draggingRows;
        private IVisualElementScheduledItem _rowDragScroll;

        private void ConfigureRowDragging()
        {
            rootVisualElement.UnregisterCallback<PointerMoveEvent>(RowPointerMove, TrickleDown.TrickleDown);
            rootVisualElement.RegisterCallback<PointerMoveEvent>(RowPointerMove, TrickleDown.TrickleDown);
            rootVisualElement.UnregisterCallback<PointerCaptureOutEvent>(RowPointerCaptureOut);
            rootVisualElement.RegisterCallback<PointerCaptureOutEvent>(RowPointerCaptureOut);
        }

        private void BeginRowDrag(PointerDownEvent evt, Object asset)
        {
            if (!evt.shiftKey || !_visible.Contains(_rowAnchor)) _rowAnchor = asset;
            _rowDragAnchor = _rowAnchor;
            _rowDragAdded = evt.ctrlKey || evt.commandKey ? _selected.ToArray() : Array.Empty<Object>();
            _rowDragStart = _rowDragPosition = evt.position;
            _rowDragPointer = evt.pointerId;
        }

        private void RowPointerMove(PointerMoveEvent evt)
        {
            if (_rowDragPointer != evt.pointerId || _rowDragAnchor == null) return;
            if ((evt.pressedButtons & 1) == 0) { CancelRowDrag(); return; }
            _rowDragPosition = evt.position;
            if (!_draggingRows)
            {
                if (Vector2.Distance(_rowDragStart, _rowDragPosition) < 5) return;
                _draggingRows = true;
                // Capture on the stable root: virtualized row labels can be recycled.
                rootVisualElement.CapturePointer(evt.pointerId);
                _rowDragScroll = rootVisualElement.schedule.Execute(ScrollRowDrag).Every(50);
            }
            SelectDraggedRows();
            evt.StopImmediatePropagation(); evt.PreventDefault();
        }

        private void ScrollRowDrag()
        {
            if (!_draggingRows) return;
            var scroll = _table.Q<ScrollView>();
            var viewport = scroll.contentViewport.worldBound;
            var direction = _rowDragPosition.y < viewport.yMin + 18 ? -1 : _rowDragPosition.y > viewport.yMax - 18 ? 1 : 0;
            if (direction == 0) return;
            scroll.verticalScroller.value = Mathf.Clamp(scroll.verticalScroller.value + direction * _table.fixedItemHeight,
                scroll.verticalScroller.lowValue, scroll.verticalScroller.highValue);
            SelectDraggedRows();
        }

        private void SelectDraggedRows()
        {
            var anchor = _visible.IndexOf(_rowDragAnchor);
            if (anchor < 0) { CancelRowDrag(); return; }
            var viewport = _table.Q<ScrollView>().contentViewport.worldBound;
            var y = Mathf.Clamp(_rowDragPosition.y, viewport.yMin + 1, viewport.yMax - 1);
            var nearest = _pinnedRows.Keys.Where(label => label.panel != null && label.userData is Object asset && _visible.Contains(asset)
                    && label.worldBound.yMax > viewport.yMin && label.worldBound.yMin < viewport.yMax)
                .OrderBy(label => Mathf.Abs(label.worldBound.center.y - y)).FirstOrDefault();
            var end = nearest?.userData is Object owner ? _visible.IndexOf(owner) : -1;
            if (end < 0) return;
            var range = _visible.Skip(Math.Min(anchor, end)).Take(Math.Abs(anchor - end) + 1);
            var selected = new HashSet<Object>(_rowDragAdded);
            selected.UnionWith(range);
            var rows = _visible.Where(selected.Contains).ToArray();
            if (!_selected.SequenceEqual(rows)) SetSelection(rows);
        }

        private bool EndRowDrag(PointerUpEvent evt)
        {
            if (_rowDragPointer != evt.pointerId) return false;
            var dragging = _draggingRows;
            if (dragging) { _rowDragPosition = evt.position; SelectDraggedRows(); }
            CancelRowDrag();
            if (!dragging) return false;
            // Do not let the list collapse the dragged range on pointer release.
            evt.StopImmediatePropagation(); evt.PreventDefault();
            return true;
        }

        private void RowPointerCaptureOut(PointerCaptureOutEvent evt)
        { if (evt.target == rootVisualElement && evt.pointerId == _rowDragPointer) CancelRowDrag(); }

        private void CancelRowDrag()
        {
            var pointer = _rowDragPointer;
            _rowDragPointer = -1; _draggingRows = false; _rowDragAnchor = null; _rowDragAdded = null;
            _rowDragScroll?.Pause(); _rowDragScroll = null;
            if (pointer >= 0 && rootVisualElement.HasPointerCapture(pointer)) rootVisualElement.ReleasePointer(pointer);
        }
    }
}
