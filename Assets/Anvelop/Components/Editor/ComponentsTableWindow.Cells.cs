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
        [SerializeField] private bool _cellMode;
        [SerializeField] private List<ComponentTableCell> _selectedCells = new List<ComponentTableCell>();
        private ComponentTableCell _cellAnchor;
        private ComponentEditBuffer _cellDraft;
        private SerializedObject _cellDraftSerialized;
        private Label _cellCount;

        private void ConfigureCellToolbar(VisualElement toolbar)
        {
            var rowActions = toolbar.Children().ToArray();
            var mode = new Toggle("Select cells") { name = "selectCellsMode", value = _cellMode };
            mode.AddToClassList("acmp-cell-mode"); toolbar.Insert(0, mode);
            _cellCount = ComponentsEditorUI.Text("", "acmp-muted"); toolbar.Add(_cellCount);
            var column = ComponentsEditorUI.Button("Select column", SelectCellColumn); column.name = "selectCellColumn"; toolbar.Add(column);
            var clear = ComponentsEditorUI.Button("Clear cells", () => { _selectedCells.Clear(); UpdateCellSelection(); });
            clear.name = "clearCells"; toolbar.Add(clear);
            void UpdateMode()
            {
                foreach (var element in rowActions) element.EnableInClassList("acmp-hidden", _cellMode);
                foreach (var element in new VisualElement[] { _cellCount, column, clear }) element.EnableInClassList("acmp-hidden", !_cellMode);
                var hint = rootVisualElement.Q<Label>("tableHint");
                if (hint != null) hint.text = _cellMode
                    ? "Click a cell; Ctrl/Cmd-click adds cells. Shift-click selects a range in one column. Enter a value on the right and Apply."
                    : "Cells edit one asset. The selection editor changes all selected assets together.";
                foreach (var cell in _cells) cell.UpdateSelection();
                if (_details != null) { _detailsKey = null; ShowDetails(); }
            }
            mode.RegisterValueChangedCallback(evt => { _cellMode = evt.newValue; UpdateMode(); });
            rootVisualElement.UnregisterCallback<PointerDownEvent>(CellPointerDown, TrickleDown.TrickleDown);
            rootVisualElement.RegisterCallback<PointerDownEvent>(CellPointerDown, TrickleDown.TrickleDown);
            rootVisualElement.schedule.Execute(UpdateMode);
        }

        private void CellPointerDown(PointerDownEvent evt)
        {
            if (!_cellMode || evt.button != 0) return;
            var element = evt.target as VisualElement;
            while (element != null && !(element.userData is CellBinding)) element = element.parent;
            if (!(element?.userData is CellBinding binding)) return;
            // Capture before the list and its input fields: cell selection must not
            // change the row selection or start an inline edit.
            evt.StopImmediatePropagation(); evt.PreventDefault();
            if (!binding.Selectable) return;
            SelectCell(binding.Target, evt.ctrlKey || evt.commandKey, evt.shiftKey);
        }

        private void SelectCell(ComponentTableCell target, bool additive, bool range)
        {
            if (!ComponentTableCells.CanSelect(target, _containerPath)) return;
            if (range && _cellAnchor != null && _cellAnchor.ColumnKey == target.ColumnKey && _visible.Contains(_cellAnchor.Owner))
            {
                if (!additive) _selectedCells.Clear();
                var from = _visible.IndexOf(_cellAnchor.Owner); var to = _visible.IndexOf(target.Owner);
                foreach (var owner in _visible.Skip(Math.Min(from, to)).Take(Math.Abs(to - from) + 1))
                    AddCell(new ComponentTableCell(owner, target.ComponentType, target.Path));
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
            if (_selectedCells.All(cell => cell.Key != target.Key) && ComponentTableCells.CanSelect(target, _containerPath)) _selectedCells.Add(target);
        }

        private void SelectCellColumn()
        {
            var anchor = _cellAnchor ?? _selectedCells.FirstOrDefault();
            if (anchor == null) return;
            _selectedCells.Clear();
            foreach (var owner in _visible) AddCell(new ComponentTableCell(owner, anchor.ComponentType, anchor.Path));
            UpdateCellSelection();
        }

        private bool CellVisible(ComponentTableCell cell) => cell.Owner != null && _visible.Contains(cell.Owner)
            && _table.columns.Any(column => column.name == cell.ColumnKey && column.visible);

        private void PruneCellSelection()
        {
            _selectedCells.RemoveAll(cell => !CellVisible(cell) || !ComponentTableCells.CanSelect(cell, _containerPath));
            if (_cellAnchor != null && !CellVisible(_cellAnchor)) _cellAnchor = null;
            foreach (var cell in _cells) cell.UpdateSelection();
            if (_cellCount != null) _cellCount.text = $"{_selectedCells.Count} cells selected";
        }

        private void UpdateCellSelection()
        {
            PruneCellSelection();
            ShowDetails();
        }

        private void ReleaseCellDraft()
        {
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
            if (_detailsKey == key) return;
            ReleaseDetails(); _detailsKey = key;
            _details.Add(ComponentsEditorUI.Text($"Edit cells · {_selectedCells.Count}", "acmp-section-title"));
            if (_selectedCells.Count == 0)
            {
                _details.Add(ComponentsEditorUI.Text("Select editable cells in the table. Shared and missing values cannot be selected.", "acmp-muted"));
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
                        _details.Add(new HelpBox("Select fields of the same type, for example only int or only string. No automatic type conversion is performed.", HelpBoxMessageType.Info));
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
            _details.Add(ComponentsEditorUI.Text(mixed ? "Current values differ. Apply replaces every selected field." : "Apply assigns this value to every selected field.", "acmp-muted"));
            var input = new PropertyField(value, "Value") { name = "cellBatchValue" };
            _details.Add(input); input.Bind(_cellDraftSerialized);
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
                QueueRefresh(false);
            }, true);
            apply.name = "applyCellValue";
            _details.Add(apply); _details.Add(feedback);
        }
    }
}
