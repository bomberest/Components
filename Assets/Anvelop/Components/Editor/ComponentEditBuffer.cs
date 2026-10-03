using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    // A uniform serialized path lets Unity handle mixed fields even when the real
    // components occupy different array indices. Buffers never become asset data.
    internal sealed class ComponentEditBuffer : ScriptableObject
    {
        // HideAndDontSave also includes NotEditable, which disables bound inspector fields.
        internal const HideFlags BufferFlags = HideFlags.HideInHierarchy | HideFlags.DontSave;
        [SerializeReference] internal IComponent value;

        internal static string Serialize(IComponent value)
        {
            var buffer = CreateInstance<ComponentEditBuffer>();
            buffer.hideFlags = BufferFlags;
            buffer.value = value;
            UnityEngine.Serialization.ManagedReferenceUtility.SetManagedReferenceIdForObject(buffer, value, 1);
            try { return JsonUtility.ToJson(buffer); }
            finally { buffer.value = null; DestroyImmediate(buffer); }
        }

        internal static IComponent Clone(string json)
        {
            var buffer = CreateInstance<ComponentEditBuffer>();
            buffer.hideFlags = BufferFlags;
            try
            {
                JsonUtility.FromJsonOverwrite(json, buffer);
                return buffer.value;
            }
            finally { buffer.value = null; DestroyImmediate(buffer); }
        }
    }

    internal sealed class ComponentMultiEditSession : IDisposable
    {
        private readonly Object[] owners;
        private readonly string path;
        private readonly Type type;
        private readonly ComponentEditBuffer[] buffers;
        private readonly string[] snapshots;
        private readonly HashSet<string> mixedPaths = new HashSet<string>();
        internal bool IsReadOnly { get; private set; }
        internal SerializedObject Serialized { get; }
        internal SerializedProperty Property => Serialized.FindProperty("value");

        internal ComponentMultiEditSession(Object[] owners, string path, Type type)
        {
            this.owners = owners;
            this.path = path;
            this.type = type;
            buffers = new ComponentEditBuffer[owners.Length];
            snapshots = new string[owners.Length];
            for (var i = 0; i < owners.Length; i++)
            {
                buffers[i] = ScriptableObject.CreateInstance<ComponentEditBuffer>();
                buffers[i].hideFlags = ComponentEditBuffer.BufferFlags;
            }
            Sync();
            Serialized = new SerializedObject(buffers);
            CaptureMixedPaths();
        }

        internal void Sync()
        {
            IsReadOnly = false;
            for (var i = 0; i < owners.Length; i++)
            {
                if (owners[i] == null) continue;
                using (var source = new SerializedObject(owners[i]))
                {
                    var container = ComponentRequirementsValidator.FindContainer(source, path);
                    var element = container == null ? null : ComponentEditorOperations.Find(container, type);
                    if (element == null) continue;
                    var raw = (IComponent)element.managedReferenceValue;
                    if (raw is SharedComponentReference) IsReadOnly = true;
                    var resolved = Components.Resolve(raw);
                    // A broken reference still needs a removable, visible row.
                    var json = ComponentEditBuffer.Serialize(resolved ?? raw);
                    if (json == snapshots[i]) continue;
                    snapshots[i] = json;
                    if (json != JsonUtility.ToJson(buffers[i])) JsonUtility.FromJsonOverwrite(json, buffers[i]);
                }
            }
            if (Serialized != null)
            {
                Serialized.SetIsDifferentCacheDirty();
                Serialized.Update();
                CaptureMixedPaths();
            }
        }

        // Virtualized table cells keep their field and buffer while changing rows.
        // A fresh snapshot ensures a later edit/Undo targets the new owner only.
        internal void Rebind(Object owner)
        {
            if (owners.Length != 1) throw new InvalidOperationException("Only single-owner sessions can be rebound.");
            owners[0] = owner;
            snapshots[0] = null;
            Sync();
        }

        private void CaptureMixedPaths()
        {
            mixedPaths.Clear();
            if (owners.Length < 2) return;
            var cursor = Property.Copy();
            var end = cursor.GetEndProperty();
            var visited = new HashSet<long>();
            var enterChildren = true;
            while (cursor.Next(enterChildren) && !SerializedProperty.EqualContents(cursor, end))
            {
                if (cursor.hasMultipleDifferentValues) mixedPaths.Add(cursor.propertyPath);
                enterChildren = cursor.propertyType != SerializedPropertyType.ManagedReference
                    || visited.Add(cursor.managedReferenceId);
            }
        }

        internal void Commit(string changedPath = null)
        {
            if (IsReadOnly) { Sync(); return; }
            var paths = new List<string>();
            if (changedPath != null) paths.Add(changedPath);
            else
            {
                var before = ScriptableObject.CreateInstance<ComponentEditBuffer>();
                before.hideFlags = ComponentEditBuffer.BufferFlags;
                JsonUtility.FromJsonOverwrite(snapshots[0], before);
                using (var previous = new SerializedObject(before))
                {
                    var cursor = Property.Copy();
                    var end = cursor.GetEndProperty();
                    var visited = new HashSet<long> { cursor.managedReferenceId };
                    var enterChildren = true;
                    while (cursor.Next(enterChildren) && !SerializedProperty.EqualContents(cursor, end))
                    {
                        var old = previous.FindProperty(cursor.propertyPath);
                        enterChildren = cursor.propertyType == SerializedPropertyType.Generic
                            || cursor.propertyType == SerializedPropertyType.ManagedReference;
                        if (cursor.propertyType == SerializedPropertyType.ManagedReference)
                        {
                            if (old == null || old.managedReferenceFullTypename != cursor.managedReferenceFullTypename)
                            {
                                paths.Add(cursor.propertyPath);
                                enterChildren = false;
                            }
                            else enterChildren = visited.Add(cursor.managedReferenceId);
                            continue;
                        }
                        if (enterChildren) continue;
                        if (old == null || !SerializedProperty.DataEquals(cursor, old)
                            || (mixedPaths.Contains(cursor.propertyPath) && !cursor.hasMultipleDifferentValues)) paths.Add(cursor.propertyPath);
                    }
                }
                before.value = null;
                Object.DestroyImmediate(before);
            }
            Serialized.ApplyModifiedPropertiesWithoutUndo();
            // Unity 2022 only writes the first managed-reference target reliably.
            // Copy the edited fields explicitly; never copy the other mixed fields.
            using (var source = new SerializedObject(buffers[0]))
                for (var i = 1; i < buffers.Length; i++)
                    using (var target = new SerializedObject(buffers[i]))
                    {
                        foreach (var changedPathItem in paths)
                        {
                            var field = source.FindProperty(changedPathItem);
                            if (field != null && target.FindProperty(changedPathItem) != null)
                                target.CopyFromSerializedProperty(field);
                        }
                        target.ApplyModifiedPropertiesWithoutUndo();
                    }
            var changed = new Dictionary<Object, string>();
            for (var i = 0; i < owners.Length; i++)
            {
                var json = JsonUtility.ToJson(buffers[i]);
                if (json != snapshots[i] && owners[i] != null) changed[owners[i]] = json;
            }
            if (changed.Count == 0) return;
            ComponentEditorOperations.Edit(owners, path, $"Edit {type.Name}", container =>
            {
                if (!changed.TryGetValue(container.serializedObject.targetObject, out var json)) return;
                var element = ComponentEditorOperations.Find(container, type);
                // The selection may have changed since the UI was built; never recreate a removed component.
                if (element == null || element.managedReferenceValue is SharedComponentReference) return;
                element.managedReferenceValue = ComponentEditBuffer.Clone(json);
                container.serializedObject.ApplyModifiedProperties();
                ComponentEditorOperations.Sort(ComponentEditorOperations.List(container));
                container.serializedObject.ApplyModifiedProperties();
            }, changedPath == null);
            Sync();
        }

        public void Dispose()
        {
            Serialized?.Dispose();
            foreach (var buffer in buffers)
                if (buffer != null)
                {
                    Undo.ClearUndo(buffer);
                    buffer.value = null;
                    Object.DestroyImmediate(buffer);
                }
        }
    }
}
