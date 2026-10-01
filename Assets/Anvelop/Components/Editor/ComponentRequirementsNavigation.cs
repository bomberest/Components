using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anvelop.Components.Editor
{
    public static class ComponentRequirementsNavigation
    {
        public static List<ComponentRequirementsProfile> FindProfiles(Type assetType, string containerPath)
        {
            return AssetDatabase.FindAssets("t:ComponentRequirementsProfile")
                .Select(guid => AssetDatabase.LoadAssetAtPath<ComponentRequirementsProfile>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(profile => profile != null && profile.IsValidationProfile && profile.AssetType == assetType && profile.ContainerPath == containerPath)
                .OrderBy(profile => AssetDatabase.GetAssetPath(profile), StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static MonoScript GetOwnerScript(UnityEngine.Object owner)
        {
            if (owner is MonoBehaviour behaviour) return MonoScript.FromMonoBehaviour(behaviour);
            return owner is ScriptableObject asset ? MonoScript.FromScriptableObject(asset) : null;
        }

        public static void OpenFor(UnityEngine.Object owner, string containerPath)
            => OpenRequirements(new[] { owner }, containerPath);

        internal static void OpenRequirements(UnityEngine.Object[] owners, string containerPath)
            => ComponentRequirementsWindow.OpenForOwners(owners, containerPath, true);

        internal static void OpenValidation(UnityEngine.Object[] owners, string containerPath)
        {
            ComponentRequirementsWindow.OpenForOwners(owners, containerPath, false);
        }
    }
}
