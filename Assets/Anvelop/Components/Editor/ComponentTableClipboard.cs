using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    // Explicit component payloads preserve sharing across windows and domain reloads.
    // Plain cell-value copies remain interoperable TSV.
    [Serializable]
    internal sealed class ComponentTableClipboard
    {
        private const string Prefix = "ANVELOP_COMPONENT_V1\n";
        public string typeName;
        public string snapshot;
        public string sourceId;
        public bool shared;
        internal Type Type => ComponentRequirementsProfile.ResolveType(typeName);
        internal ComponentsAsset SourceAsset => !string.IsNullOrEmpty(sourceId) && GlobalObjectId.TryParse(sourceId, out var id)
            ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as ComponentsAsset : null;

        internal static ComponentsAsset Source(ComponentTableCell cell, string path)
            => cell == null ? null : Source(cell.Owner, path, cell.ComponentType);

        private static ComponentsAsset Source(Object owner, string path, Type type)
        {
            if (owner == null) return null;
            using (var serialized = new SerializedObject(owner))
            {
                var container = ComponentRequirementsValidator.FindContainer(serialized, path);
                var entry = container == null ? null : ComponentEditorOperations.Find(container, type);
                if (entry?.managedReferenceValue is SharedComponentReference reference) return reference.Source;
                return path == "_components" && entry != null ? owner as ComponentsAsset : null;
            }
        }

        internal static ComponentTableClipboard Capture(ComponentTableCell cell, string path, bool asShared)
            => Capture(cell.Owner, path, cell.ComponentType, asShared);

        internal static ComponentTableClipboard Capture(Object owner, string path, Type type, bool asShared = false)
        {
            using (var serialized = new SerializedObject(owner))
            {
                var container = ComponentRequirementsValidator.FindContainer(serialized, path);
                var entry = container == null ? null : ComponentEditorOperations.Find(container, type);
                var value = ComponentsContainer.Resolve(entry?.managedReferenceValue as IComponent);
                if (value == null) throw new InvalidOperationException("The component or its shared source is missing.");
                var source = Source(owner, path, type);
                if (asShared && (source == null || !EditorUtility.IsPersistent(source)))
                    throw new InvalidOperationException("A shared copy requires a saved ComponentsAsset source. Copy this component locally or choose a shared source first.");
                return new ComponentTableClipboard
                {
                    typeName = type.AssemblyQualifiedName,
                    snapshot = ComponentEditBuffer.Serialize(value),
                    sourceId = source != null ? GlobalObjectId.GetGlobalObjectIdSlow(source).ToString() : "",
                    shared = asShared
                };
            }
        }

        internal string Encode() => Prefix + JsonUtility.ToJson(this);
        internal static ComponentTableClipboard Decode(string text)
        {
            if (text == null || !text.StartsWith(Prefix, StringComparison.Ordinal)) return null;
            try { return JsonUtility.FromJson<ComponentTableClipboard>(text.Substring(Prefix.Length)); }
            catch (ArgumentException) { return null; }
        }

        internal string Paste(Object[] targets, string path, Type targetType, bool asShared)
        {
            var type = Type;
            if (type == null || type != targetType || !ComponentsContainer.IsSupportedType(type)) return "The copied component type does not match this column.";
            if (targets == null || targets.Length == 0) return "Select target assets first.";
            targets = targets.Distinct().ToArray();
            var source = SourceAsset;
            if (asShared && (source == null || source.Container.FindLocal(type) == null)) return "The shared source or its local component is unavailable.";
            if (asShared && targets.Contains(source)) return "An asset cannot reference itself.";
            IComponent local;
            try { local = ComponentEditBuffer.Clone(snapshot); }
            catch (Exception) { return "The copied component snapshot is invalid."; }
            if (local == null || local.GetType() != type) return "The copied snapshot does not match the component type.";
            foreach (var target in targets)
            {
                if (target == null || !ComponentRequirementsValidator.CanEdit(target)) return "A target is unavailable or read-only. No changes were applied.";
                using (var serialized = new SerializedObject(target))
                    if (ComponentRequirementsValidator.FindContainer(serialized, path) == null) return "A target has no matching Components container.";
            }
            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();
            try
            {
                ComponentEditorOperations.Edit(targets, path, asShared ? $"Paste shared {type.Name}" : $"Paste local {type.Name}", container =>
                {
                    var entry = ComponentEditorOperations.Find(container, type);
                    var list = ComponentEditorOperations.List(container);
                    if (entry == null) { var index = list.arraySize; list.arraySize++; entry = list.GetArrayElementAtIndex(index); }
                    entry.managedReferenceValue = asShared ? (IComponent)new SharedComponentReference(source, type) : ComponentEditBuffer.Clone(snapshot);
                    container.serializedObject.ApplyModifiedProperties();
                    ComponentEditorOperations.Sort(ComponentEditorOperations.List(container));
                    container.serializedObject.ApplyModifiedProperties();
                }, false);
            }
            catch (Exception)
            {
                Undo.RevertAllDownToGroup(group);
                return "The component could not be pasted. No changes were applied.";
            }
            return null;
        }
    }
}
