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

        public static void OpenFor(ScriptableObject owner, string containerPath)
        {
            if (owner == null) return;
            var profiles = FindProfiles(owner.GetType(), containerPath);
            if (profiles.Count == 1)
            {
                Select(profiles[0]);
                return;
            }
            if (profiles.Count > 1)
            {
                var menu = new GenericMenu();
                foreach (var profile in profiles)
                    menu.AddItem(new GUIContent(AssetDatabase.GetAssetPath(profile)), false, () => Select(profile));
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
                serialized.FindProperty("_assetScript").objectReferenceValue = MonoScript.FromScriptableObject(owner);
                serialized.FindProperty("_containerPath").stringValue = containerPath;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.CreateAsset(created, path);
            AssetDatabase.SaveAssetIfDirty(created);
            Select(created);
        }

        private static void Select(ComponentRequirementsProfile profile)
        {
            Selection.activeObject = profile;
            EditorGUIUtility.PingObject(profile);
        }
    }
}
