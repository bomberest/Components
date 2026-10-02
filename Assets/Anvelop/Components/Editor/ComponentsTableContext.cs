using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    /// <summary>A snapshot of a table's selection. Values are resolved afresh when read.</summary>
    public sealed class ComponentsTableContext
    {
        public ComponentsTableWindow Window { get; }
        public Type AssetType { get; }
        public string ContainerPath { get; }
        public IReadOnlyList<Object> Assets { get; }
        public IReadOnlyList<Object> VisibleAssets { get; }
        public IReadOnlyList<Object> SelectedAssets { get; }
        public IReadOnlyList<ComponentsTableCellContext> SelectedCells { get; }

        internal ComponentsTableContext(ComponentsTableWindow window, Type type, string path,
            IEnumerable<Object> assets, IEnumerable<Object> visible, IEnumerable<Object> selected,
            IEnumerable<ComponentTableCell> cells)
        {
            Window = window; AssetType = type; ContainerPath = path;
            Assets = Array.AsReadOnly(assets.ToArray());
            VisibleAssets = Array.AsReadOnly(visible.ToArray());
            SelectedAssets = Array.AsReadOnly(selected.ToArray());
            SelectedCells = Array.AsReadOnly(cells.Select(cell => new ComponentsTableCellContext(cell, path)).ToArray());
        }

        /// <summary>Queue a refresh; rescan discovers newly created or deleted assets.</summary>
        public void Refresh(bool rescan = false)
        {
            if (Window != null) Window.RefreshFromExtension(rescan);
        }

        /// <summary>Write to this window's table console on Unity's main thread.</summary>
        public void Log(string message, LogType type = LogType.Log)
        {
            if (Window != null) Window.Log(message, type);
        }

        /// <summary>Show or hide this table's console without clearing it.</summary>
        public void ShowConsole(bool visible = true)
        {
            if (Window != null) Window.ShowConsole(visible);
        }

        /// <summary>Clear this table's console messages.</summary>
        public void ClearConsole()
        {
            if (Window != null) Window.ClearConsole();
        }

        /// <summary>
        /// Compute values for every selected cell before writing. Returns null on success or an error.
        /// The callback must only compute a value, without changing assets. Return the same boxed
        /// type as TryGetValue (Unity boxes enum values as their underlying numeric value).
        /// Shared/read-only cells and constraint violations reject the entire edit. Component edits use grouped Undo.
        /// </summary>
        public string SetSelectedValues(Func<ComponentsTableCellContext, object> value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            var values = new List<object>();
            var types = new List<string>();
            foreach (var cell in SelectedCells)
            {
                if (!cell.CanEdit || !cell.TryGetValue(out var current)) return "A selected field is missing or read-only. No changes were applied.";
                var next = value(cell);
                var valid = ComponentTableCells.Read(cell.Target, ContainerPath, property =>
                {
                    types.Add(ComponentTableCells.Compatibility(cell.Target, property));
                    if (property.propertyType == SerializedPropertyType.ObjectReference)
                        return next == null || next is Object && cell.ValueType != null && cell.ValueType.IsInstanceOfType(next);
                    return current != null && next != null && current.GetType() == next.GetType();
                });
                if (!valid) return "Return the same boxed value type as the selected field. No changes were applied.";
                values.Add(next);
            }
            var error = ComponentTableCells.ApplyValues(SelectedCells.Select(cell => cell.Target).ToArray(), ContainerPath, values, types);
            if (error == null) Refresh();
            return error;
        }
    }

    /// <summary>A stable owner/component/field address; never retains a SerializedProperty.</summary>
    public sealed class ComponentsTableCellContext
    {
        internal ComponentTableCell Target { get; }
        private readonly string containerPath;
        public Object Owner => Target.Owner;
        public Type ComponentType => Target.ComponentType;
        public string PropertyPath => Target.Path;
        public bool IsAssetName => Target.IsAssetName;
        public Type ValueType => ComponentTableCells.FieldType(Target);
        public bool CanEdit => ComponentTableCells.CanSelect(Target, containerPath);

        internal ComponentsTableCellContext(ComponentTableCell cell, string path)
        { Target = new ComponentTableCell(cell.Owner, cell.ComponentType, cell.Path); containerPath = path; }

        /// <summary>Read a boxed serialized value, including a shared source. False means the field is unavailable.</summary>
        public bool TryGetValue(out object value)
        {
            object result = null;
            var found = ComponentTableCells.Read(Target, containerPath, property =>
            {
                if (!ComponentTableCells.Supported(property)) return false;
                result = property.boxedValue;
                return true;
            });
            value = result;
            return found;
        }

        /// <summary>Read numeric fields only; strings, booleans and enums are excluded.</summary>
        public bool TryGetNumber(out double value)
        {
            double result = 0;
            var found = ComponentTableCells.Read(Target, containerPath, property =>
            {
                if (property == null || (property.propertyType != SerializedPropertyType.Integer &&
                    property.propertyType != SerializedPropertyType.Float)) return false;
                result = Convert.ToDouble(property.boxedValue);
                return true;
            });
            value = result;
            return found;
        }
    }
}
