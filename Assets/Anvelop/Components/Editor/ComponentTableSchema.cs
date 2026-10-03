using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Anvelop.Components.Editor
{
    internal sealed class ComponentTableColumn
    {
        internal readonly Type ComponentType;
        internal readonly string Path;
        internal readonly string Title;
        internal readonly bool Complex;
        internal readonly bool ImageValue;
        internal ComponentTableColumn(Type componentType, string path, string title, bool complex)
        {
            ComponentType = componentType; Path = path; Title = title;
            ImageValue = path.Length > 0 && ComponentFieldInfo.Get(componentType, path).ImageValue;
            Complex = complex && !ImageValue;
        }
        internal string Key => ComponentType.FullName + ":" + Path;
    }

    // Owns column discovery and stable metadata; visibility only updates style keys.
    internal sealed class ComponentTableSchema
    {
        private string typeKey, signature;
        private readonly Dictionary<Type, bool> alternate = new Dictionary<Type, bool>();
        private readonly Dictionary<Type, string> firstVisible = new Dictionary<Type, string>();
        private HashSet<string> visible = new HashSet<string>(StringComparer.Ordinal);
        private HashSet<string> nextVisible = new HashSet<string>(StringComparer.Ordinal);
        internal IReadOnlyList<ComponentTableColumn> Columns { get; private set; } = Array.Empty<ComponentTableColumn>();

        internal bool Refresh(Dictionary<Type, IComponent> samples)
        {
            var nextKey = string.Join("|", samples.OrderBy(pair => pair.Key.AssemblyQualifiedName, StringComparer.Ordinal)
                .Select(pair => pair.Key.AssemblyQualifiedName + (pair.Value == null ? ":broken" : ":ok")));
            if (typeKey == nextKey && signature != null) return false;
            var columns = CollectColumns(samples);
            var nextSignature = ColumnSignature(columns);
            typeKey = nextKey;
            if (signature == nextSignature) return false;
            signature = nextSignature; Columns = columns;
            alternate.Clear(); visible.Clear(); firstVisible.Clear();
            foreach (var column in columns)
                if (!alternate.ContainsKey(column.ComponentType)) alternate[column.ComponentType] = alternate.Count % 2 != 0;
            return true;
        }

        internal bool UpdateVisibility(IEnumerable<string> keys)
        {
            nextVisible.Clear();
            foreach (var key in keys) nextVisible.Add(key);
            if (visible.SetEquals(nextVisible)) return false;
            var previous = visible; visible = nextVisible; nextVisible = previous;
            firstVisible.Clear();
            foreach (var column in Columns)
                if (visible.Contains(column.Key) && !firstVisible.ContainsKey(column.ComponentType))
                    firstVisible[column.ComponentType] = column.Key;
            return true;
        }

        internal bool IsFirstVisible(Type type, string key) => firstVisible.TryGetValue(type, out var first) && first == key;
        internal bool IsAlternate(Type type) => alternate.TryGetValue(type, out var value) && value;
        internal void Reset() { typeKey = null; signature = null; }
        private static string ColumnSignature(List<ComponentTableColumn> specs)
        {
            var signature = new StringBuilder(1024);
            foreach (var spec in specs)
                signature.Append(spec.Key).Append(spec.Complex ? '!' : '.').Append(spec.Title).Append('\n');
            return signature.ToString();
        }

        private List<ComponentTableColumn> CollectColumns(Dictionary<Type, IComponent> samples)
        {
            var specs = new List<ComponentTableColumn>();
            var buffer = ScriptableObject.CreateInstance<ComponentEditBuffer>();
            buffer.hideFlags = ComponentEditBuffer.BufferFlags;
            try
            {
                var ordered = samples.Select(pair =>
                    {
                        var sample = pair.Value;
                        if (sample == null)
                            try { sample = (IComponent)Activator.CreateInstance(pair.Key); }
                            catch (Exception) { /* Keep broken references visible even if the component cannot be constructed. */ }
                        return (type: pair.Key, value: pair.Value, orderSample: sample);
                    })
                    .OrderBy(pair => pair.orderSample, Comparer<IComponent>.Create(ComponentOrderSettings.instance.Compare))
                    .ThenBy(pair => pair.type.FullName, StringComparer.Ordinal);
                foreach (var item in ordered)
                {
                    var pair = new KeyValuePair<Type, IComponent>(item.type, item.value);
                    if (pair.Value == null) { specs.Add(new ComponentTableColumn(pair.Key, "", "Status", true)); continue; }
                    buffer.value = pair.Value;
                    using (var serialized = new SerializedObject(buffer))
                    {
                        var root = serialized.FindProperty("value");
                        var cursor = root.Copy();
                        var end = root.GetEndProperty();
                        var enter = true;
                        var count = 0;
                        while (cursor.NextVisible(enter) && !SerializedProperty.EqualContents(cursor, end))
                        {
                            enter = cursor.propertyType == SerializedPropertyType.Generic && !cursor.isArray && cursor.hasVisibleChildren;
                            if (enter) continue;
                            var relative = cursor.propertyPath.Substring("value.".Length);
                            var complex = cursor.isArray && cursor.propertyType != SerializedPropertyType.String
                                || cursor.propertyType == SerializedPropertyType.ManagedReference || cursor.propertyType == SerializedPropertyType.Generic
                                || cursor.propertyType == SerializedPropertyType.Bounds || cursor.propertyType == SerializedPropertyType.BoundsInt
                                || cursor.propertyType == SerializedPropertyType.Rect || cursor.propertyType == SerializedPropertyType.RectInt
                                || RequiresExpandedColumnEditor(cursor, pair.Key, relative);
                            specs.Add(new ComponentTableColumn(pair.Key, relative, ObjectNames.NicifyVariableName(relative.Replace('.', ' ')), complex));
                            count++;
                        }
                        if (count == 0) specs.Add(new ComponentTableColumn(pair.Key, "", "", true));
                    }
                }
            }
            finally { buffer.value = null; UnityEngine.Object.DestroyImmediate(buffer); }
            return specs;
        }

        private static bool RequiresExpandedColumnEditor(SerializedProperty property, Type type, string path)
        {
            if (property.propertyType == SerializedPropertyType.String && ComponentFieldInfo.Get(type, path).MultilineValue) return true;
            try { return EditorGUI.GetPropertyHeight(property, GUIContent.none, true) > 26; }
            // Custom drawers may also depend on an IMGUI view. Column discovery runs
            // from UI Toolkit callbacks; defer these fields to the expanded editor.
            catch (ArgumentException) when (Event.current == null) { return true; }
        }

    }
}
