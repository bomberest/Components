using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        internal static readonly string[] BuiltInCellMenuPaths = new[]
        {
            "Copy/Field values", "Copy/Component as local copy", "Copy/Component as shared reference  Ctrl/Cmd+Shift+C",
            "Paste/Field values", "Paste/Whole component as local copy", "Paste/Whole component as shared reference",
            "Sharing/Use shared source…", "Sharing/Change source…", "Sharing/Open source", "Sharing/Make local copy",
            "Edit component in Inspector"
        }.Select(path => "Selection/" + path).ToArray();

        private Object[] ComponentTargets(ComponentTableCell cell)
        {
            if (_selectedCells.Any(selected => selected.Key == cell.Key))
                return _selectedCells.Where(selected => selected.ComponentType == cell.ComponentType).Select(selected => selected.Owner).Distinct().ToArray();
            return _selected.Contains(cell.Owner) ? _selected.ToArray() : new[] { cell.Owner };
        }

        /// <summary>
        /// Opens the Choose Shared Source window for the component a cell shows, so the
        /// source can be replaced without leaving the table.
        /// </summary>
        internal void ChooseSharedSource(ComponentTableCell cell)
        {
            if (cell?.ComponentType == null) return;
            using (var serialized = new SerializedObject(ComponentTargets(cell)))
                ComponentPickerWindow.ShowReference(serialized, _containerPath, cell.ComponentType,
                    ComponentTableClipboard.Source(cell, _containerPath));
        }

        internal void BuildCellMenu(DropdownMenu menu, ComponentTableCell cell)
        {
            var source = ComponentTableClipboard.Source(cell, _containerPath);
            var readable = ComponentTableCells.CanRead(cell, _containerPath);
            var hasComponent = false;
            using (var serialized = new SerializedObject(cell.Owner))
            {
                var container = ComponentRequirementsValidator.FindContainer(serialized, _containerPath);
                var entry = container == null ? null : ComponentEditorOperations.Find(container, cell.ComponentType);
                hasComponent = ComponentsContainer.Resolve(entry?.managedReferenceValue as IComponent) != null;
            }
            var editable = ComponentRequirementsValidator.CanEdit(cell.Owner);
            void Add(string title, Action action, bool enabled = true) => menu.AppendAction(title, _ => action(),
                enabled ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            Add("Copy/Field values", () => { SelectForMenu(cell); CopyCellValues(); }, readable);
            Add("Copy/Component as local copy", () => CopyComponent(cell, false), hasComponent);
            Add("Copy/Component as shared reference  Ctrl/Cmd+Shift+C", () => CopyComponent(cell, true), source != null && hasComponent);
            var payload = ComponentTableClipboard.Decode(EditorGUIUtility.systemCopyBuffer);
            Add("Paste/Field values", () => { SelectForMenu(cell); PasteCellValues(); }, payload == null && editable);
            Add("Paste/Whole component as local copy", () => PasteComponent(cell, false), payload?.Type == cell.ComponentType && editable);
            Add("Paste/Whole component as shared reference", () => PasteComponent(cell, true), payload?.Type == cell.ComponentType && payload.SourceAsset != null && editable);
            menu.AppendSeparator();
            BuildCellCommandsMenu(menu, cell);
            menu.AppendSeparator();
            Add(source == null ? "Sharing/Use shared source…" : "Sharing/Change source…", () =>
            {
                using (var serialized = new SerializedObject(ComponentTargets(cell)))
                    ComponentPickerWindow.ShowReference(serialized, _containerPath, cell.ComponentType);
            }, editable);
            Add("Sharing/Open source", () => ShowSharedSource(source, cell.ComponentType), source != null);
            Add("Sharing/Make local copy", () =>
            {
                ComponentEditorOperations.MakeLocal(ComponentTargets(cell), _containerPath, cell.ComponentType); Refresh(false);
            }, source != null && editable);
            Add("Edit component in Inspector", () => EditDetails(cell.Owner, cell.ComponentType));
        }

        private void SelectForMenu(ComponentTableCell cell)
        {
            if (!_selectedCells.Any(selected => selected.Key == cell.Key) && ComponentTableCells.CanRead(cell, _containerPath)) SelectCell(cell, false, false);
            _activeCell = cell;
        }

        private void CopyComponent(ComponentTableCell cell, bool shared)
        {
            if (_selectedCells.Any(selected => selected.Key == cell.Key)
                && _selectedCells.Any(selected => selected.Owner != cell.Owner || selected.ComponentType != cell.ComponentType))
            { ClipboardMessage("Select one component to copy a component snapshot or reference. Field values can copy a rectangular block."); return; }
            try
            {
                EditorGUIUtility.systemCopyBuffer = ComponentTableClipboard.Capture(cell, _containerPath, shared).Encode();
                ClipboardMessage(shared ? "Copied a shared component reference. Paste preserves the link; Paste Special can create a local copy."
                    : "Copied a local component snapshot. Pasting replaces the whole component.");
            }
            catch (InvalidOperationException exception) { ClipboardMessage(exception.Message); }
        }

        private void PasteComponent(ComponentTableCell cell, bool shared)
        {
            var payload = ComponentTableClipboard.Decode(EditorGUIUtility.systemCopyBuffer);
            if (payload == null) { ClipboardMessage("Copy a component first."); return; }
            if (_selectedCells.Any(selected => selected.Key == cell.Key) && _selectedCells.Any(selected => selected.ComponentType != cell.ComponentType))
            { ClipboardMessage("Select cells from one component type before pasting a whole component."); return; }
            var error = payload.Paste(ComponentTargets(cell), _containerPath, cell.ComponentType, shared);
            if (error == null) Refresh(false);
            ClipboardMessage(error ?? (shared ? "Pasted as shared references. Undo is available." : "Pasted as local copies. Undo is available."));
        }

        private void ShowPasteMenu(ComponentTableCell cell)
        {
            var menu = new GenericMenu();
            var payload = ComponentTableClipboard.Decode(EditorGUIUtility.systemCopyBuffer);
            if (payload == null) menu.AddItem(new GUIContent("Paste field values"), false, PasteCellValues);
            else
            {
                menu.AddItem(new GUIContent("Paste whole component as local copy"), false, () => PasteComponent(cell, false));
                if (payload.SourceAsset != null) menu.AddItem(new GUIContent("Paste whole component as shared reference"), false, () => PasteComponent(cell, true));
                else menu.AddDisabledItem(new GUIContent("Paste whole component as shared reference (no source)"));
            }
            menu.ShowAsContext();
        }
    }
}
