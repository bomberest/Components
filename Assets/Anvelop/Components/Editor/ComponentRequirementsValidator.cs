using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Container = Anvelop.Components.Components;

namespace Anvelop.Components.Editor
{
    public static class ComponentRequirementsValidator
    {
        public static bool IsSupportedOwner(Type type) => type != null
            && (typeof(ScriptableObject).IsAssignableFrom(type) || typeof(MonoBehaviour).IsAssignableFrom(type));

        public static string GetLocation(UnityEngine.Object target)
        {
            if (target == null) return "";
            var assetPath = AssetDatabase.GetAssetPath(target);
            if (!(target is MonoBehaviour behaviour)) return assetPath;
            var names = new Stack<string>();
            for (var current = behaviour.transform; current != null; current = current.parent)
                names.Push($"{current.name}[{current.GetSiblingIndex()}]");
            var scene = behaviour.gameObject.scene;
            var stage = PrefabStageUtility.GetPrefabStage(behaviour.gameObject);
            var source = !string.IsNullOrEmpty(assetPath) ? assetPath
                : stage != null ? stage.assetPath + " (Prefab Mode)"
                : string.IsNullOrEmpty(scene.path) ? scene.name + " (unsaved scene)" : scene.path;
            var index = Array.IndexOf(behaviour.GetComponents(behaviour.GetType()), behaviour) + 1;
            return $"{source} / {string.Join("/", names)} / {behaviour.GetType().Name} #{index}";
        }

        internal static bool CanEdit(UnityEngine.Object target)
        {
            if (target == null || (target.hideFlags & HideFlags.NotEditable) != 0) return false;
            if (EditorUtility.IsPersistent(target)) return AssetDatabase.IsOpenForEdit(target);
            if (!(target is MonoBehaviour behaviour)) return true;
            var stage = PrefabStageUtility.GetPrefabStage(behaviour.gameObject);
            var path = stage != null ? stage.assetPath : behaviour.gameObject.scene.path;
            return string.IsNullOrEmpty(path) || AssetDatabase.IsOpenForEdit(path);
        }

        internal static SerializedProperty FindContainer(SerializedObject serialized, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            var property = serialized.FindProperty(path);
            return property != null && property.propertyType == SerializedPropertyType.Generic
                && !property.isArray && property.boxedValue is Container ? property : null;
        }

        public sealed class Result
        {
            public UnityEngine.Object Asset { get; internal set; }
            public List<Type> Missing { get; } = new List<Type>();
            public List<string> Errors { get; } = new List<string>();
            public ComponentRequirementsMode RequirementsMode { get; internal set; }
            public bool HasRequirements { get; internal set; }
            public bool IsValid => Missing.Count == 0 && Errors.Count == 0;
        }

        public static List<string> ValidateProfile(ComponentRequirementsProfile profile)
        {
            var errors = new List<string>();
            if (profile == null)
            {
                errors.Add("Select a requirements profile.");
                return errors;
            }
            var type = profile.AssetType;
            if (profile.IsValidationProfile && !IsSupportedOwner(type))
                errors.Add("Choose a ScriptableObject or MonoBehaviour target type.");
            if (profile.IsValidationProfile && string.IsNullOrWhiteSpace(profile.ContainerPath))
                errors.Add(ComponentContainerPaths.Find(type).Count > 1
                    ? "Several Components fields found. Choose a Container in the requirements profile."
                    : "No serialized Components field found on the selected type.");
            var requirements = profile.GetRequirements(out var inheritanceError);
            if (inheritanceError != null) errors.Add(inheritanceError);
            foreach (var requirement in requirements)
                if (!Container.IsSupportedType(ComponentRequirementsProfile.ResolveType(requirement.TypeName)))
                    errors.Add($"Required component type is missing or unsupported in '{requirement.Source.name}': {requirement.TypeName}");
            return errors;
        }

        // Exact concrete types match the container's uniqueness and Add semantics.
        public static Result Validate(ComponentRequirementsProfile profile, UnityEngine.Object asset)
        {
            var result = new Result { Asset = asset };
            if (profile == null) { result.Errors.AddRange(ValidateProfile(null)); return result; }
            if (!profile.IsValidationProfile)
            {
                result.Errors.Add("This profile only provides inherited requirements. Select a Validation profile to validate objects.");
                return result;
            }
            if (asset == null || profile.AssetType == null || !profile.AssetType.IsInstanceOfType(asset))
            {
                result.Errors.Add("Object does not match the profile's target type.");
                return result;
            }
            return Validate(asset, profile.ContainerPath, new[] { profile });
        }

        /// <summary>Validates the container's mode, matching type profiles and local requirements.</summary>
        public static Result Validate(UnityEngine.Object asset, string containerPath)
        {
            var profiles = asset != null ? ComponentRequirementsNavigation.FindProfiles(asset.GetType(), containerPath)
                : new List<ComponentRequirementsProfile>();
            return Validate(asset, containerPath, profiles);
        }

        private static Result Validate(UnityEngine.Object asset, string path, IEnumerable<ComponentRequirementsProfile> profiles)
        {
            var result = new Result { Asset = asset };
            if (asset == null) { result.Errors.Add("Object is unavailable."); return result; }
            using (var serialized = new SerializedObject(asset))
            {
                var container = FindContainer(serialized, path);
                if (container == null)
                {
                    result.Errors.Add($"Components field not found: {path}");
                    return result;
                }
                var requirements = ComponentRequirementsResolution.Resolve(container, ComponentRequirementsResolution.FromProfiles(profiles));
                result.RequirementsMode = requirements.Mode;
                result.HasRequirements = requirements.HasRequirements;
                result.Errors.AddRange(requirements.Errors);
                var list = ComponentEditorOperations.List(container);
                var present = new HashSet<Type>();
                for (var i = 0; i < list.arraySize; i++)
                {
                    var raw = list.GetArrayElementAtIndex(i).managedReferenceValue as IComponent;
                    var value = Components.Resolve(raw);
                    if (raw is SharedComponentReference reference && value == null)
                        result.Errors.Add($"Broken shared component: {reference.ComponentType?.Name ?? "unknown type"}. The source must directly own the component.");
                    else if (value == null)
                        result.Errors.Add($"Component entry {i + 1} is null or has a missing script.");
                    else if (!present.Add(value.GetType()))
                        result.Errors.Add($"Duplicate component: {value.GetType().FullName}");
                }
                foreach (var required in requirements.Types)
                    if (!present.Contains(required)) result.Missing.Add(required);
            }
            return result;
        }

        public static List<Result> Scan(ComponentRequirementsProfile profile)
        {
            var results = new List<Result>();
            if (profile == null || !profile.IsValidationProfile || !IsSupportedOwner(profile.AssetType)) return results;
            if (typeof(MonoBehaviour).IsAssignableFrom(profile.AssetType))
            {
                var seen = new HashSet<Component>();
                void Collect(GameObject root)
                {
                    foreach (var component in root.GetComponentsInChildren(profile.AssetType, true))
                        if (component != null && seen.Add(component))
                            results.Add(Validate(profile, component));
                }
                foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                    if (prefab != null) Collect(prefab);
                }
                for (var i = 0; i < SceneManager.sceneCount; i++)
                {
                    var scene = SceneManager.GetSceneAt(i);
                    if (!scene.isLoaded || EditorSceneManager.IsPreviewScene(scene)) continue;
                    foreach (var root in scene.GetRootGameObjects()) Collect(root);
                }
                var stage = PrefabStageUtility.GetCurrentPrefabStage();
                if (stage != null && stage.prefabContentsRoot != null) Collect(stage.prefabContentsRoot);
                return results.OrderBy(result => GetLocation(result.Asset), StringComparer.OrdinalIgnoreCase).ToList();
            }
            // Load all objects at matching paths so sub-assets are validated as well.
            foreach (var guid in AssetDatabase.FindAssets($"t:{profile.AssetType.Name}", new[] { "Assets" }))
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)))
                    if (asset != null && profile.AssetType.IsInstanceOfType(asset))
                        results.Add(Validate(profile, asset));
            return results.OrderBy(result => AssetDatabase.GetAssetPath(result.Asset), StringComparer.OrdinalIgnoreCase)
                .ThenBy(result => result.Asset.name, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }
}
