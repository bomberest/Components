using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    [Serializable]
    internal sealed class ComponentTableCell
    {
        [SerializeField] internal Object Owner;
        [SerializeField] private string componentType;
        [SerializeField] internal string Path;
        internal bool IsAssetName => string.IsNullOrEmpty(componentType) && Path == "m_Name";
        internal Type ComponentType => Type.GetType(componentType ?? "", false);
        internal string ColumnKey => IsAssetName ? "asset" : ComponentType?.FullName + ":" + Path;
        internal string Key => (Owner != null ? Owner.GetInstanceID() : 0) + ":" + componentType + ":" + Path;
        internal ComponentTableCell(Object owner, Type type, string path)
        { Owner = owner; componentType = type?.AssemblyQualifiedName; Path = path; }
        internal static ComponentTableCell AssetName(Object owner) => new ComponentTableCell(owner, null, "m_Name");
    }

    internal static class ComponentTableCells
    {
        internal static SerializedProperty Find(SerializedObject serialized, string containerPath, ComponentTableCell cell)
        {
            if (cell.IsAssetName) return serialized.FindProperty("m_Name");
            var container = ComponentRequirementsValidator.FindContainer(serialized, containerPath);
            var component = container == null ? null : ComponentEditorOperations.Find(container, cell.ComponentType);
            if (component == null || component.managedReferenceValue is SharedComponentReference || string.IsNullOrEmpty(cell.Path)) return null;
            return component.FindPropertyRelative(cell.Path);
        }

        internal static bool Supported(SerializedProperty property)
        {
            if (property == null || !property.editable) return false;
            switch (property.propertyType)
            {
                case SerializedPropertyType.Integer: case SerializedPropertyType.Float:
                case SerializedPropertyType.String: case SerializedPropertyType.Boolean:
                case SerializedPropertyType.Enum: case SerializedPropertyType.Color:
                case SerializedPropertyType.ObjectReference: case SerializedPropertyType.LayerMask:
                case SerializedPropertyType.Vector2: case SerializedPropertyType.Vector3:
                case SerializedPropertyType.Vector4: case SerializedPropertyType.Quaternion:
                case SerializedPropertyType.Vector2Int: case SerializedPropertyType.Vector3Int:
                case SerializedPropertyType.Character: case SerializedPropertyType.Hash128: return true;
                default: return false;
            }
        }

        internal static bool CanSelect(ComponentTableCell cell, string containerPath)
        {
            if (cell?.Owner == null || !ComponentRequirementsValidator.CanEdit(cell.Owner)) return false;
            if (cell.IsAssetName) return ComponentTableAssetActions.CanModify(new[] { cell.Owner });
            using (var serialized = new SerializedObject(cell.Owner)) return Supported(Find(serialized, containerPath, cell));
        }

        internal static T Read<T>(ComponentTableCell cell, string containerPath, Func<SerializedProperty, T> read)
        {
            if (cell?.Owner == null) return read(null);
            using (var owner = new SerializedObject(cell.Owner))
            {
                if (cell.IsAssetName) return read(owner.FindProperty("m_Name"));
                var container = ComponentRequirementsValidator.FindContainer(owner, containerPath);
                var component = container == null ? null : ComponentEditorOperations.Find(container, cell.ComponentType);
                if (component?.managedReferenceValue is SharedComponentReference reference)
                {
                    if (reference.Source == null || reference.Value == null) return read(null);
                    using (var source = new SerializedObject(reference.Source))
                    {
                        var local = ComponentEditorOperations.Find(source.FindProperty("_components"), cell.ComponentType);
                        return read(string.IsNullOrEmpty(cell.Path) ? null : local?.FindPropertyRelative(cell.Path));
                    }
                }
                return read(string.IsNullOrEmpty(cell.Path) ? null : component?.FindPropertyRelative(cell.Path));
            }
        }

        internal static bool CanRead(ComponentTableCell cell, string path) => Read(cell, path, Supported);

        private static FieldInfo Field(ComponentTableCell cell)
        {
            var type = cell.ComponentType;
            FieldInfo field = null;
            foreach (var part in cell.Path.Split('.'))
            {
                field = null;
                for (var current = type; current != null && field == null; current = current.BaseType)
                    field = current.GetField(part, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field == null) return null;
                type = field.FieldType;
            }
            return field;
        }

        internal static string Compatibility(ComponentTableCell cell, SerializedProperty property) =>
            property.propertyType + ":" + property.type + ":" + Field(cell)?.FieldType.AssemblyQualifiedName;

        /// <summary>Declared type of the field a column points at, or null when it is not a leaf field.</summary>
        internal static Type FieldType(ComponentTableCell cell) => cell.IsAssetName ? typeof(string) : Field(cell)?.FieldType;

        // Resolve each path afresh: sorting, Undo, filtering and shared-source changes
        // must never redirect an edit to a different component or write through a link.
        internal static string Apply(IReadOnlyList<ComponentTableCell> cells, string containerPath,
            ComponentTableCell origin, SerializedProperty value)
        {
            return ApplyValues(cells, containerPath,
                Enumerable.Repeat(value.boxedValue, cells.Count).ToArray(),
                Enumerable.Repeat(Compatibility(origin, value), cells.Count).ToArray());
        }

        internal static string ApplyValues(IReadOnlyList<ComponentTableCell> cells, string containerPath,
            IReadOnlyList<object> values, IReadOnlyList<string> types)
        {
            if (cells.Count == 0) return "Select editable cells first.";
            if (cells.Count != values.Count || cells.Count != types.Count) return "Clipboard dimensions do not match the selection.";
            if (cells.Any(cell => cell.IsAssetName))
            {
                if (!cells.All(cell => cell.IsAssetName && CanSelect(cell, containerPath)) || values.Any(value => !(value is string)))
                    return "Select editable asset names only. No changes were applied.";
                var problem = ComponentTableAssetActions.BuildRenamePlan(cells.Select(cell => cell.Owner).ToArray(), values.Cast<string>().ToArray(), true, out var names);
                return problem ?? ComponentTableAssetActions.ApplyRename(names, out _);
            }
            var owners = new Dictionary<Object, SerializedObject>();
            var fields = new List<SerializedProperty>();
            try
            {
                for (var i = 0; i < cells.Count; i++)
                {
                    var cell = cells[i];
                    var desired = values[i];
                    var expected = types[i];
                    if (cell.Owner == null || !ComponentRequirementsValidator.CanEdit(cell.Owner)) return "A selected asset is unavailable or read-only. Select the cells again.";
                    if (!owners.TryGetValue(cell.Owner, out var serialized)) owners[cell.Owner] = serialized = new SerializedObject(cell.Owner);
                    var target = Find(serialized, containerPath, cell);
                    if (!Supported(target)) return "A selected field is missing or read-only. No changes were applied.";
                    if (Compatibility(cell, target) != expected) return "Select fields of the same type. No changes were applied.";
                    if (target.propertyType == SerializedPropertyType.Integer || target.propertyType == SerializedPropertyType.Float)
                    {
                        var number = Convert.ToDouble(desired);
                        var attributes = Field(cell)?.GetCustomAttributes(true) ?? Array.Empty<object>();
                        foreach (var attribute in attributes)
                        {
                            if (attribute is MinAttribute min && number < min.min)
                                return $"{cell.Owner.name} / {target.displayName} requires a value of at least {min.min}.";
                            if (attribute is RangeAttribute range && (number < range.min || number > range.max))
                                return $"{cell.Owner.name} / {target.displayName} requires {range.min}–{range.max}.";
                        }
                    }
                    fields.Add(target);
                }
                Undo.IncrementCurrentGroup();
                var group = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName($"Edit {cells.Count} component cells");
                try
                {
                    for (var i = 0; i < fields.Count; i++) fields[i].boxedValue = values[i];
                    foreach (var serialized in owners.Values)
                    {
                        serialized.ApplyModifiedProperties();
                        var container = ComponentRequirementsValidator.FindContainer(serialized, containerPath);
                        ComponentEditorOperations.Sort(ComponentEditorOperations.List(container));
                        serialized.ApplyModifiedProperties();
                    }
                    Undo.CollapseUndoOperations(group);
                }
                catch
                {
                    Undo.RevertAllDownToGroup(group);
                    throw;
                }
                return null;
            }
            finally { foreach (var serialized in owners.Values) serialized.Dispose(); }
        }
    }
}
