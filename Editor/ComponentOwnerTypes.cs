using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anvelop.Components.Editor
{
    [InitializeOnLoad]
#if UNITY_6000_6_OR_NEWER
    // Project metadata is invalidated by project changes, not by entering Play mode.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static class ComponentOwnerTypes
    {
        private static List<MonoScript> _owners;
        private static List<MonoScript> _assets;
        private static readonly Dictionary<MonoScript, string> Labels = new Dictionary<MonoScript, string>();

        static ComponentOwnerTypes() => EditorApplication.projectChanged += () => _owners = null;

        internal static List<MonoScript> Scripts(bool includeBehaviours)
        {
            if (_owners == null)
            {
                Labels.Clear();
                _owners = AssetDatabase.FindAssets("t:MonoScript")
                    .Select(guid => AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(guid)))
                    .Where(script =>
                    {
                        var type = script != null ? script.GetClass() : null;
                        return type != null && !type.IsAbstract && !type.ContainsGenericParameters
                            && ComponentRequirementsValidator.IsSupportedOwner(type) && ComponentContainerPaths.Find(type).Count > 0;
                    }).Distinct().ToList();
                foreach (var group in _owners.GroupBy(script => script.GetClass().Name))
                    foreach (var script in group)
                        Labels[script] = ObjectNames.NicifyVariableName(script.GetClass().Name)
                            + (group.Count() > 1 ? " (" + script.GetClass().FullName + ")" : "");
                _owners.Sort((left, right) => ComponentsTableWindow.CompareNaturalText(Label(left), Label(right)));
                _assets = _owners.Where(script => typeof(ScriptableObject).IsAssignableFrom(script.GetClass())).ToList();
            }
            return includeBehaviours ? _owners : _assets;
        }

        internal static string Label(MonoScript script) => script != null
            ? Labels.TryGetValue(script, out var label) ? label : ObjectNames.NicifyVariableName(script.GetClass()?.Name ?? script.name)
            : "None";
    }
}
