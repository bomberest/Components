using System;
using UnityEditor;

namespace Anvelop.Components.Editor
{
    // Serialized properties belong to their owner. A shared source always has its
    // own container path, regardless of where the referencing owner stores data.
    internal static class ComponentSerializedValues
    {
        internal const string SharedContainerPath = "_components";

        internal static T Read<T>(SerializedProperty container, Type type, string path, Func<SerializedProperty, T> read)
        {
            var component = container == null ? null : ComponentEditorOperations.Find(container, type);
            if (component?.managedReferenceValue is SharedComponentReference reference)
            {
                if (reference.Source == null || reference.Value == null) return read(null);
                using (var source = new SerializedObject(reference.Source))
                {
                    var local = ComponentEditorOperations.Find(source.FindProperty(SharedContainerPath), type);
                    return read(string.IsNullOrEmpty(path) ? null : local?.FindPropertyRelative(path));
                }
            }
            return read(string.IsNullOrEmpty(path) ? null : component?.FindPropertyRelative(path));
        }
    }
}
