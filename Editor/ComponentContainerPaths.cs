using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Anvelop.Components.Editor
{
#if UNITY_6000_6_OR_NEWER
    // Cached type metadata remains valid until the next code reload.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class ComponentContainerPaths
    {
        private static readonly Dictionary<Type, string[]> Cache = new Dictionary<Type, string[]>();

        public static IReadOnlyList<string> Find(Type assetType)
        {
            if (assetType == null) return Array.Empty<string>();
            if (Cache.TryGetValue(assetType, out var paths)) return paths;
            var found = new List<string>();
            Collect(assetType, "", new HashSet<Type>(), found);
            return Cache[assetType] = found.Distinct().ToArray();
        }

        public static string Resolve(Type assetType, string preferredPath)
        {
            var paths = Find(assetType);
            if (paths.Contains(preferredPath)) return preferredPath;
            return paths.Count == 1 ? paths[0] : null;
        }

        private static void Collect(Type type, string prefix, HashSet<Type> ancestors, List<string> paths)
        {
            if (!ancestors.Add(type)) return;
            for (var current = type; current != null && current != typeof(ScriptableObject)
                && current != typeof(MonoBehaviour) && current != typeof(UnityEngine.Object); current = current.BaseType)
            {
                foreach (var field in current.GetFields(BindingFlags.Instance | BindingFlags.Public
                    | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (field.IsInitOnly || field.IsNotSerialized
                        || (!field.IsPublic && !field.IsDefined(typeof(SerializeField))
                            && !field.IsDefined(typeof(SerializeReference)))) continue;
                    var path = prefix + field.Name;
                    if (field.FieldType == typeof(ComponentsContainer)) paths.Add(path);
                    else if (field.FieldType.IsSerializable && !field.FieldType.IsPrimitive
                        && !field.FieldType.IsEnum && field.FieldType != typeof(string)
                        && !field.FieldType.IsArray && !field.FieldType.IsGenericType
                        && !typeof(UnityEngine.Object).IsAssignableFrom(field.FieldType))
                        Collect(field.FieldType, path + ".", ancestors, paths);
                }
            }
            ancestors.Remove(type);
        }
    }
}
