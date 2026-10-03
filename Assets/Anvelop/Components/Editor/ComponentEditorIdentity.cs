using UnityEditor;
using UnityEngine;
#if UNITY_6000_6_OR_NEWER
using ObjectId = UnityEngine.EntityId;
#else
using ObjectId = System.Int32;
#endif
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    // Keep the full native identifier; Unity 6.6 EntityIds cannot be reduced to InstanceIDs.
    internal static class ComponentEditorIdentity
    {
        internal static ObjectId EditorId(this Object owner)
        {
            if (owner == null) return default;
#if UNITY_6000_6_OR_NEWER
            return owner.GetEntityId();
#else
            return owner.GetInstanceID();
#endif
        }

        internal static ObjectId EditorId(this ChangeAssetObjectPropertiesEventArgs change)
        {
#if UNITY_6000_6_OR_NEWER
            return change.entityId;
#else
            return change.instanceId;
#endif
        }

        internal static ObjectId EditorId(this ChangeGameObjectOrComponentPropertiesEventArgs change)
        {
#if UNITY_6000_6_OR_NEWER
            return change.entityId;
#else
            return change.instanceId;
#endif
        }

        internal static Object EditorObject(this ChangeAssetObjectPropertiesEventArgs change)
        {
#if UNITY_6000_6_OR_NEWER
            return EditorUtility.EntityIdToObject(change.entityId);
#else
            return EditorUtility.InstanceIDToObject(change.instanceId);
#endif
        }

        internal static bool HasMissingObjectReference(this SerializedProperty property)
        {
            if (property.objectReferenceValue != null) return false;
#if UNITY_6000_6_OR_NEWER
            return property.objectReferenceEntityIdValue != EntityId.None;
#else
            return property.objectReferenceInstanceIDValue != 0;
#endif
        }
    }
}
