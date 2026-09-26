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
                .Where(profile => profile != null && profile.AssetType == assetType && profile.ContainerPath == containerPath)
                .OrderBy(profile => AssetDatabase.GetAssetPath(profile), StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static MonoScript GetOwnerScript(UnityEngine.Object owner)
        {
            if (owner is MonoBehaviour behaviour) return MonoScript.FromMonoBehaviour(behaviour);
            return owner is ScriptableObject asset ? MonoScript.FromScriptableObject(asset) : null;
        }

        public static void OpenFor(UnityEngine.Object owner, string containerPath)
            => OpenFor(owner, containerPath, Select);

        internal static void OpenValidation(UnityEngine.Object[] owners, string containerPath)
        {
            if (owners == null || owners.Length == 0) return;
            OpenFor(owners[0], containerPath, profile => ComponentRequirementsWindow.OpenForSelection(profile, owners));
        }

        private static void OpenFor(UnityEngine.Object owner, string containerPath, Action<ComponentRequirementsProfile> open)
        {
            if (owner == null || GetOwnerScript(owner) == null) return;
            var profiles = FindProfiles(owner.GetType(), containerPath);
            if (profiles.Count == 1)
            {
                open(profiles[0]);
                return;
            }
            if (profiles.Count > 1)
            {
                var menu = new GenericMenu();
                foreach (var profile in profiles)
                    menu.AddItem(new GUIContent(AssetDatabase.GetAssetPath(profile)), false, () => open(profile));
                menu.ShowAsContext();
                return;
            }
            if (!EditorUtility.DisplayDialog("Component requirements",
                $"No requirements profile exists for {owner.GetType().Name} / {containerPath}. Create one?", "Create", "Cancel")) return;
            var path = EditorUtility.SaveFilePanelInProject("Create requirements profile",
                owner.GetType().Name + "Requirements", "asset", "Choose where to save this requirements profile.");
            if (string.IsNullOrEmpty(path)) return;
            var created = ScriptableObject.CreateInstance<ComponentRequirementsProfile>();
            using (var serialized = new SerializedObject(created))
            {
                serialized.FindProperty("_assetScript").objectReferenceValue = GetOwnerScript(owner);
                serialized.FindProperty("_containerPath").stringValue = containerPath;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.CreateAsset(created, path);
            AssetDatabase.SaveAssetIfDirty(created);
            open(created);
        }

        private static void Select(ComponentRequirementsProfile profile)
        {
            Selection.activeObject = profile;
            EditorGUIUtility.PingObject(profile);
        }
    }
}
