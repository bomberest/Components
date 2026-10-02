using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        [SerializeField] private List<ComponentTableCell> _selectedCells = new List<ComponentTableCell>();
        private ComponentTableCell _cellAnchor;
        private ComponentEditBuffer _cellDraft;
        private SerializedObject _cellDraftSerialized;
        private Label _cellCount;
        private string _cellEditorKey;
        private bool _draggingCells;
        private bool _cellPointerCaptured;
        private Vector2 _dragStart;
        private ComponentTableCell _activeCell;

        private void ConfigureCellSelection(VisualElement statusBar)
        {
            ConfigureRowDragging();
            _cellCount = ComponentsEditorUI.Text("", "acmp-muted"); _cellCount.name = "selectedCellCount";
            statusBar.Add(_cellCount);
            rootVisualElement.UnregisterCallback<PointerDownEvent>(CellPointerDown, TrickleDown.TrickleDown);
            rootVisualElement.RegisterCallback<PointerDownEvent>(CellPointerDown, TrickleDown.TrickleDown);
            rootVisualElement.UnregisterCallback<PointerMoveEvent>(CellPointerMove);
            rootVisualElement.RegisterCallback<PointerMoveEvent>(CellPointerMove);
            rootVisualElement.UnregisterCallback<PointerUpEvent>(CellPointerUp, TrickleDown.TrickleDown);
            rootVisualElement.RegisterCallback<PointerUpEvent>(CellPointerUp, TrickleDown.TrickleDown);
        }

        private void CellPointerDown(PointerDownEvent evt)
        {
            CancelRowDrag();
            _draggingCells = false; _cellPointerCaptured = false;
            if (evt.button != 0) return;
            var element = evt.target as VisualElement;
            while (element != null && !(element.userData is CellBinding))
            {
                if (element.name == "sharedSourcePicker") return;
                element = element.parent;
            }
            var binding = element?.userData as CellBinding;
            foreach (var editing in _cells.Where(cell => cell.Editing && cell != binding).ToArray()) editing.EndEdit();
            // Clicking a cell keeps the row selection and points the Inspector pane at
            // that component instead of emptying the pane.
            if (binding != null) ShowCellInspector(binding);
            if (binding == null || !binding.Selectable || binding.Editing) return;
            if (!evt.ctrlKey && !evt.commandKey && !evt.shiftKey && _selectedCells.Count == 1
                && _selectedCells[0].Key == binding.Target.Key
                && (ComponentTableCells.CanSelect(binding.Target, _containerPath) || binding.Shared))
            {
                // A shared cell opens its source, and that pane must survive the row
                // selection the list would otherwise perform on release.
                if (binding.Shared)
                {
                    _cellPointerCaptured = true;
                    evt.StopImmediatePropagation(); evt.PreventDefault();
                    _table.Focus();
                }
                ActivateCell(binding, evt.clickCount >= 2);
                return;
            }
            _cellPointerCaptured = true;
            evt.StopImmediatePropagation(); evt.PreventDefault();
            SelectCell(binding.Target, evt.ctrlKey || evt.commandKey, evt.shiftKey);
            _table.Focus();
            if (evt.clickCount == 2) { ActivateCell(binding, true); return; }
            _dragStart = evt.position;
            _draggingCells = !evt.ctrlKey && !evt.commandKey;
        }

        /// <summary>
        /// Activation of a cell: editing starts for an editable value, while a shared
        /// value has nothing to edit and points the pane at its source instead. A double
        /// click forces the shared inspector open; a single click leaves the pane as it
        /// is, and an editable cell never opens it.
        /// </summary>
        private void ActivateCell(CellBinding binding, bool doubleClick)
        {
            if (binding.Shared && ComponentTableClipboard.Source(binding.Target, _containerPath) is ComponentsAsset source)
            {
                ShowSharedSource(source, binding.Target.ComponentType, doubleClick);
                return;
            }
            binding.BeginEdit();
        }

        private void CellPointerMove(PointerMoveEvent evt)
        {
            if (!_draggingCells || evt.pressedButtons != 1 || Vector2.Distance(_dragStart, evt.position) < 5) return;
            var element = rootVisualElement.panel.Pick(evt.position);
            while (element != null && !(element.userData is CellBinding)) element = element.parent;
            if (element?.userData is CellBinding binding && binding.Selectable && binding.Target.Key != _activeCell?.Key)
                SelectCell(binding.Target, false, true);
        }

        private void CellPointerUp(PointerUpEvent evt)
        {
            if (EndRowDrag(evt)) return;
            _draggingCells = false;
            if (!_cellPointerCaptured) return;
            // The native list also selects rows on release. Consume the matching
            // release so it cannot replace a cell selection with an asset selection.
            _cellPointerCaptured = false;
            evt.StopImmediatePropagation(); evt.PreventDefault();
        }

        private void TableEscape(KeyDownEvent evt)
        {
            if (ViewShortcut(evt)) return;
            if (evt.keyCode != KeyCode.Escape) return;
            if (_assetRenameInput != null)
            { EndAssetNameEdit(false); evt.StopPropagation(); evt.PreventDefault(); return; }
            if (_viewTabsInteraction?.IsActive == true)
            { _viewTabsInteraction.Cancel(); evt.StopPropagation(); evt.PreventDefault(); return; }
            var rename = rootVisualElement.Q<TextField>("renameTableView");
            if (rename != null && evt.target is VisualElement editingName && (editingName == rename || rename.Contains(editingName))) return;
            CancelRowDrag();
            if (_savedFiltersInteraction?.IsActive == true)
            {
                _savedFiltersInteraction.Cancel(); evt.StopPropagation(); evt.PreventDefault(); return;
            }
            if (SavedFilterEditorOpen && evt.target is VisualElement target && _savedFilterEditor.Contains(target))
            {
                CancelSavedFilterEditor(); evt.StopPropagation(); evt.PreventDefault(); return;
            }
            // Escape closes the filter suggestions before it clears a table selection,
            // and keeps them closed while the query stays the same.
            if (CompletionOpen)
            {
                DismissCompletion();
                evt.StopPropagation(); evt.PreventDefault();
                return;
            }
            if (_cells.Any(cell => cell.Editing)) return;
            if (_selected.Count == 0 && _selectedCells.Count == 0) return;
            DismissCompletion();
            SetSelection(Array.Empty<UnityEngine.Object>());
            _table.Focus();
            evt.StopPropagation(); evt.PreventDefault();
        }

        private void CellKeyDown(KeyDownEvent evt)
        {
            if (_assetRenameInput != null) return;
            if (evt.keyCode == KeyCode.F2 && _selectedCells.Count == 0 && _selected.Count > 0)
            {
                BeginAssetNameEdit(_selected.Contains(_rowAnchor) ? _rowAnchor : _selected[0]);
                evt.StopPropagation(); evt.PreventDefault(); return;
            }
            var current = _activeCell ?? _selectedCells.LastOrDefault();
            if (current == null) return;
            if ((evt.ctrlKey || evt.commandKey) && evt.shiftKey && (evt.keyCode == KeyCode.C || evt.keyCode == KeyCode.V))
            {
                if (evt.keyCode == KeyCode.C) CopyComponent(current, true); else ShowPasteMenu(current);
                evt.StopPropagation(); evt.PreventDefault(); return;
            }
            if ((evt.ctrlKey || evt.commandKey) && evt.keyCode == KeyCode.V)
            {
                var payload = ComponentTableClipboard.Decode(EditorGUIUtility.systemCopyBuffer);
                if (payload != null)
                { PasteComponent(current, payload.shared); evt.StopPropagation(); evt.PreventDefault(); return; }
            }
            if (_cells.Any(cell => cell.Editing)) return;
            if (evt.keyCode == KeyCode.F2)
                _cells.Where(cell => cell.Bound && cell.Target.Key == current.Key).OrderByDescending(cell => cell.VisiblePinned).FirstOrDefault()?.BeginEdit();
            else if (evt.keyCode == KeyCode.Return)
                _cellEditor.Q("unity-text-input")?.Q<TextElement>()?.Focus();
            else if (evt.keyCode == KeyCode.Escape)
            { _selectedCells.Clear(); UpdateCellSelection(); }
            else if ((evt.ctrlKey || evt.commandKey) && evt.keyCode == KeyCode.C)
            { if (evt.shiftKey) CopyComponent(current, true); else CopyCells(); }
            else if ((evt.ctrlKey || evt.commandKey) && evt.keyCode == KeyCode.V)
            { if (evt.shiftKey) ShowPasteMenu(current); else PasteCells(); }
            else
            {
                var columns = VisibleFields();
                var x = columns.FindIndex(column => column.ColumnKey == current.ColumnKey);
                var y = _visible.IndexOf(current.Owner);
                switch (evt.keyCode)
                {
                    case KeyCode.LeftArrow: x--; break;
                    case KeyCode.RightArrow: x++; break;
                    case KeyCode.UpArrow: y--; break;
                    case KeyCode.DownArrow: y++; break;
                    case KeyCode.Tab: x += evt.shiftKey ? -1 : 1; break;
                    default: return;
                }
                if (x >= 0 && x < columns.Count && y >= 0 && y < _visible.Count)
                {
                    var column = columns[x];
                    SelectCell(new ComponentTableCell(_visible[y], column.ComponentType, column.Path), false, evt.shiftKey && evt.keyCode != KeyCode.Tab);
                    if (!_cells.Any(cell => cell.Bound && cell.Target.Key == _activeCell?.Key)) _table.ScrollToItem(y);
                }
            }
            evt.StopPropagation(); evt.PreventDefault();
        }

        private List<ComponentTableCell> VisibleFields() => OrderedColumns()
            .Where(column => column.visible && _columnFields.ContainsKey(column.name))
            .Select(column => _columnFields[column.name]).ToList();

        private void SelectColumn(Type type, string path, bool additive)
        {
            if (!additive) _selectedCells.Clear();
            foreach (var owner in _visible) AddCell(new ComponentTableCell(owner, type, path));
            _cellAnchor = _selectedCells.FirstOrDefault();
            _activeCell = _cellAnchor;
            // A column is about one component, so the pane shows it for the rows that
            // stay selected instead of emptying itself.
            ShowComponentInspector(type);
            UpdateCellSelection(); _table.Focus();
        }

        private void SelectCell(ComponentTableCell target, bool additive, bool range)
        {
            if (!ComponentTableCells.CanRead(target, _containerPath)) return;
            // Cell selection no longer clears the rows: the Inspector pane keeps editing
            // the selected assets while cells drive the common-value bar.
            _activeCell = target;
            if (range && _cellAnchor != null && _visible.Contains(_cellAnchor.Owner))
            {
                if (!additive) _selectedCells.Clear();
                var from = _visible.IndexOf(_cellAnchor.Owner); var to = _visible.IndexOf(target.Owner);
                var columns = VisibleFields();
                var left = columns.FindIndex(column => column.ColumnKey == _cellAnchor.ColumnKey);
                var right = columns.FindIndex(column => column.ColumnKey == target.ColumnKey);
                foreach (var owner in _visible.Skip(Math.Min(from, to)).Take(Math.Abs(to - from) + 1))
                    foreach (var column in columns.Skip(Math.Min(left, right)).Take(Math.Abs(right - left) + 1))
                        AddCell(new ComponentTableCell(owner, column.ComponentType, column.Path));
            }
            else
            {
                if (!additive) _selectedCells.Clear();
                var existing = _selectedCells.FirstOrDefault(cell => cell.Key == target.Key);
                if (existing != null && additive) _selectedCells.Remove(existing);
                else AddCell(target);
                _cellAnchor = target;
            }
            UpdateCellSelection();
        }

        private void AddCell(ComponentTableCell target)
        {
            if (_selectedCells.All(cell => cell.Key != target.Key) && ComponentTableCells.CanRead(target, _containerPath)) _selectedCells.Add(target);
        }

        private void SelectCellColumn()
        {
            var anchor = _cellAnchor ?? _selectedCells.FirstOrDefault();
            if (anchor == null) return;
            _selectedCells.Clear();
            foreach (var owner in _visible) AddCell(new ComponentTableCell(owner, anchor.ComponentType, anchor.Path));
            ShowComponentInspector(anchor.ComponentType);
            UpdateCellSelection();
        }

        private bool CellVisible(ComponentTableCell cell) => cell.Owner != null && _visible.Contains(cell.Owner)
            && _table.columns.Any(column => column.name == cell.ColumnKey && column.visible);

        private void PruneCellSelection()
        {
            _selectedCells.RemoveAll(cell => !CellVisible(cell) || !ComponentTableCells.CanRead(cell, _containerPath));
            if (_cellAnchor != null && !CellVisible(_cellAnchor)) _cellAnchor = null;
            if (_activeCell != null && !CellVisible(_activeCell)) _activeCell = null;
            foreach (var cell in _cells) cell.UpdateSelection();
            if (_cellCount != null) _cellCount.text = $"· {_selectedCells.Count} {(_selectedCells.Count == 1 ? "cell" : "cells")} selected";
        }

        private void UpdateCellSelection()
        {
            PruneCellSelection();
            ShowDetails();
        }

        private void ReleaseCellDraft()
        {
            _cellEditorKey = null;
            _cellEditor?.Unbind(); _cellEditor?.Clear();
            _cellDraftSerialized?.Dispose(); _cellDraftSerialized = null;
            if (_cellDraft != null)
            {
                Undo.ClearUndo(_cellDraft);
                _cellDraft.value = null; DestroyImmediate(_cellDraft); _cellDraft = null;
            }
        }

        private void ShowCellEditor()
        {
            var key = "cells:" + _containerPath + ":" + string.Join("|", _selectedCells.Select(cell => cell.Key));
            if (_cellEditor == null || _cellEditorKey == key) return;
            ReleaseCellDraft(); _cellEditorKey = key;
            _cellEditor.EnableInClassList("acmp-hidden", _selectedCells.Count == 0);
            _tableFeedback.Clear();
            if (_selectedCells.Count == 0) return;
            var line = new VisualElement(); line.AddToClassList("acmp-cell-edit-line"); _cellEditor.Add(line);
            line.Add(ComponentsEditorUI.Text(_selectedCells.Count == 0 ? "Value" : $"{_selectedCells.Count} cells", "acmp-section-title"));
            if (_selectedCells.Any(cell => !ComponentTableCells.CanSelect(cell, _containerPath)))
            {
                line.Add(ComponentsEditorUI.Text("Includes shared or read-only fields · right-click to change source or make a local copy.", "acmp-muted"));
                return;
            }
            var origin = _selectedCells[0];
            object firstValue = null;
            string compatibility = null;
            var mixed = false;
            foreach (var cell in _selectedCells)
                using (var serialized = new SerializedObject(cell.Owner))
                {
                    var property = ComponentTableCells.Find(serialized, _containerPath, cell);
                    if (!ComponentTableCells.Supported(property)) return;
                    var kind = ComponentTableCells.Compatibility(cell, property);
                    if (compatibility == null) { compatibility = kind; firstValue = property.boxedValue; }
                    else if (compatibility != kind)
                    {
                        line.Add(new HelpBox("Select fields of the same type, for example only int or only string. No automatic type conversion is performed.", HelpBoxMessageType.Info));
                        return;
                    }
                    else mixed |= !Equals(firstValue, property.boxedValue);
                }
            using (var serialized = new SerializedObject(origin.Owner))
            {
                var container = ComponentRequirementsValidator.FindContainer(serialized, _containerPath);
                var component = ComponentEditorOperations.Find(container, origin.ComponentType).managedReferenceValue as IComponent;
                _cellDraft = CreateInstance<ComponentEditBuffer>();
                _cellDraft.hideFlags = ComponentEditBuffer.BufferFlags;
                _cellDraft.value = ComponentEditBuffer.Clone(ComponentEditBuffer.Serialize(component));
            }
            _cellDraftSerialized = new SerializedObject(_cellDraft);
            var value = _cellDraftSerialized.FindProperty("value").FindPropertyRelative(origin.Path);
            line.Add(ComponentsEditorUI.Text(mixed ? "Mixed values" : origin.Owner.name, "acmp-muted"));
            line.Add(ComponentsEditorUI.Text("Value", "acmp-muted"));
            var input = new PropertyField(value, "Value") { name = "cellBatchValue" };
            line.Add(input); input.Bind(_cellDraftSerialized);
            var feedback = new HelpBox("", HelpBoxMessageType.Info) { name = "cellBatchFeedback" };
            feedback.AddToClassList("acmp-hidden");
            var apply = ComponentsEditorUI.Button($"Apply to {_selectedCells.Count} cells", () =>
            {
                if (_selectedCells.Any(cell => !CellVisible(cell)))
                { UpdateCellSelection(); return; }
                _cellDraftSerialized.ApplyModifiedPropertiesWithoutUndo();
                string error;
                try { error = ComponentTableCells.Apply(_selectedCells, _containerPath, origin, value); }
                catch (Exception exception) { error = exception.Message; Debug.LogException(exception); }
                feedback.text = error ?? $"Updated {_selectedCells.Count} cells. Undo is available.";
                feedback.messageType = error == null ? HelpBoxMessageType.Info : HelpBoxMessageType.Warning;
                feedback.RemoveFromClassList("acmp-hidden");
                Log(feedback.text, error == null ? LogType.Log : LogType.Warning);
                QueueRefresh(false);
            }, true);
            apply.name = "applyCellValue";
            line.Add(apply); _tableFeedback.Clear(); _tableFeedback.Add(feedback);
        }
    }
}
