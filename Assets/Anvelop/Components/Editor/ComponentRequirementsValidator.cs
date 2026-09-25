using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Container = Anvelop.Components.Components;

namespace Anvelop.Components.Editor
{
    public static class ComponentRequirementsValidator
    {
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
            if (type == null || !typeof(ScriptableObject).IsAssignableFrom(type))
                errors.Add("Asset Script must define a ScriptableObject class.");
            if (string.IsNullOrWhiteSpace(profile.ContainerPath))
                errors.Add(ComponentContainerPaths.Find(type).Count > 1
                    ? "Several Components fields found. Choose a Container in the requirements profile."
                    : "No serialized Components field found on the selected asset type.");
            foreach (var name in profile.RequiredTypes.Distinct())
                if (!Container.IsSupportedType(ComponentRequirementsProfile.ResolveType(name)))
                    errors.Add($"Required component type is missing or unsupported: {name}");
            return errors;
        }

        // Exact concrete types match the container's uniqueness and Add semantics.
        public static Result Validate(ComponentRequirementsProfile profile, UnityEngine.Object asset)
        {
            var result = new Result { Asset = asset };
            result.Errors.AddRange(ValidateProfile(profile));
            if (result.Errors.Count > 0) return result;
            if (asset == null || !profile.AssetType.IsInstanceOfType(asset))
            {
                result.Errors.Add("Asset does not match the profile's ScriptableObject type.");
                return result;
            }
            using (var serialized = new SerializedObject(asset))
            {
                var container = FindContainer(serialized, profile.ContainerPath);
                if (container == null)
                {
                    result.Errors.Add($"Components field not found: {profile.ContainerPath}");
                    return result;
                }
                var list = ComponentEditorOperations.List(container);
                var present = new HashSet<Type>();
                for (var i = 0; i < list.arraySize; i++)
                {
                    var value = list.GetArrayElementAtIndex(i).managedReferenceValue;
                    if (value == null)
                        result.Errors.Add($"Component entry {i + 1} is null or has a missing script.");
                    else if (!present.Add(value.GetType()))
                        result.Errors.Add($"Duplicate component: {value.GetType().FullName}");
                }
                foreach (var name in profile.RequiredTypes.Distinct())
                {
                    var required = ComponentRequirementsProfile.ResolveType(name);
                    if (!present.Contains(required)) result.Missing.Add(required);
                }
            }
            return result;
        }

        public static List<Result> Scan(ComponentRequirementsProfile profile)
        {
            var results = new List<Result>();
            if (profile == null || profile.AssetType == null
                || !typeof(ScriptableObject).IsAssignableFrom(profile.AssetType)) return results;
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
