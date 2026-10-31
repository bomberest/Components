using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    // Asset discovery, component snapshots and preview cache have one owner,
    // independent of the window's selection, controls and column layout.
    internal sealed class ComponentTableDataSource
    {
        private readonly List<Object> _assets = new List<Object>();
        private Type assetType;
        private string containerPath;
        private Dictionary<Object, string> _contents = new Dictionary<Object, string>();
        private readonly Dictionary<Object, Dictionary<Type, IComponent>> _rawRows = new Dictionary<Object, Dictionary<Type, IComponent>>();
        private readonly Dictionary<Object, HashSet<Type>> _missingRequiredComponents = new Dictionary<Object, HashSet<Type>>();
        internal IReadOnlyList<Object> Assets => _assets;
        internal IReadOnlyDictionary<Object, HashSet<Type>> MissingRequired => _missingRequiredComponents;

        internal sealed class Snapshot
        {
            internal Dictionary<Type, IComponent> Samples;
            internal HashSet<Object> Changed;
        }

        internal Snapshot Refresh(Type type, string path, bool rescan, bool cacheRows,
            HashSet<Type> required, Comparison<Object> compare, Func<SerializedProperty, ComponentRequirementsResolution> resolveRequirements = null)
        {
            var valid = type != null && typeof(ScriptableObject).IsAssignableFrom(type) && !string.IsNullOrEmpty(path);
            rescan |= assetType != type || containerPath != path;
            assetType = type; containerPath = path;
            _rawRows.Clear(); _missingRequiredComponents.Clear();
            if (rescan || !valid)
            {
                _assets.Clear();
                var seen = new HashSet<Object>();
                if (valid)
                    foreach (var guid in AssetDatabase.FindAssets("t:" + type.Name, new[] { "Assets" }))
                        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)))
                            if (asset != null && asset.GetType() == type && seen.Add(asset)) _assets.Add(asset);
                _assets.Sort(compare);
            }
            _assets.RemoveAll(asset => asset == null);
            var samples = new Dictionary<Type, IComponent>();
            var contents = new Dictionary<Object, string>();
            var changed = new HashSet<Object>();
            foreach (var asset in _assets)
            {
                HashSet<Type> missing = null;
                var content = new StringBuilder();
                var row = cacheRows ? new Dictionary<Type, IComponent>() : null;
                if (row != null) _rawRows[asset] = row;
                using (var serialized = new SerializedObject(asset))
                {
                    var container = ComponentRequirementsValidator.FindContainer(serialized, path);
                    var requirements = container != null ? resolveRequirements?.Invoke(container) : null;
                    var types = requirements != null ? requirements.Types : required;
                    missing = types.Count > 0 ? new HashSet<Type>(types) : null;
                    required.UnionWith(types);
                    if (requirements != null)
                    {
                        content.Append("requirements:").Append((int)requirements.Mode);
                        foreach (var requiredType in types) content.Append('|').Append(requiredType.AssemblyQualifiedName);
                    }
                    var list = container == null ? null : ComponentEditorOperations.List(container);
                    for (var i = 0; list != null && i < list.arraySize; i++)
                    {
                        var raw = list.GetArrayElementAtIndex(i).managedReferenceValue as IComponent;
                        var componentType = ComponentsContainer.ComponentType(raw);
                        if (componentType != null && row != null && !row.ContainsKey(componentType)) row[componentType] = raw;
                        var value = ComponentsContainer.Resolve(raw);
                        if (value != null) missing?.Remove(value.GetType());
                        content.Append('|').Append(componentType?.AssemblyQualifiedName);
                        if (raw is SharedComponentReference reference)
                            content.Append("shared:").Append(reference.Source.EditorId().ToString()).Append(value == null);
                        if (componentType != null && (!samples.ContainsKey(componentType) || samples[componentType] == null)) samples[componentType] = value;
                    }
                }
                contents[asset] = content.ToString();
                if (missing != null) _missingRequiredComponents[asset] = missing;
                if (!_contents.TryGetValue(asset, out var previous) || previous != contents[asset]) changed.Add(asset);
            }
            _contents = contents;
            foreach (var requiredType in required)
                if (!samples.ContainsKey(requiredType)) samples[requiredType] = null;
            return new Snapshot { Samples = samples, Changed = changed };
        }

        internal IComponent GetRaw(Object owner, Type type, string path)
        {
            if (!_rawRows.TryGetValue(owner, out var row))
            {
                row = new Dictionary<Type, IComponent>();
                using (var serialized = new SerializedObject(owner))
                {
                    var container = ComponentRequirementsValidator.FindContainer(serialized, path);
                    var list = container == null ? null : ComponentEditorOperations.List(container);
                    for (var i = 0; list != null && i < list.arraySize; i++)
                    {
                        var raw = list.GetArrayElementAtIndex(i).managedReferenceValue as IComponent;
                        var componentType = ComponentsContainer.ComponentType(raw);
                        if (componentType != null && !row.ContainsKey(componentType)) row[componentType] = raw;
                    }
                }
                _rawRows[owner] = row;
            }
            return row.TryGetValue(type, out var value) ? value : null;
        }
        internal void InvalidateRow(Object owner) => _rawRows.Remove(owner);
        internal void ClearRowCache() => _rawRows.Clear();
        internal void Reset() { _contents.Clear(); _rawRows.Clear(); }
    }
}
