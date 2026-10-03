using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Compilation;

namespace Anvelop.Components.Editor
{
#if UNITY_6000_6_OR_NEWER
    // Script locations are Editor metadata, independent of the Play session.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static class ComponentSourceNavigation
    {
        private static readonly Dictionary<Type, (MonoScript script, int line)> Cache =
            new Dictionary<Type, (MonoScript script, int line)>();

        internal static (MonoScript script, int line) Find(Type type)
        {
            if (Cache.TryGetValue(type, out var cached)) return cached;
            var assembly = CompilationPipeline.GetAssemblies().FirstOrDefault(item => item.name == type.Assembly.GetName().Name);
            var matches = new List<(MonoScript script, int line)>();
            if (assembly != null)
                foreach (var path in assembly.sourceFiles)
                {
                    var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                    if (script == null) continue;
                    if (script.GetClass() == type) return Cache[type] = (script, 1);
                    // A source file can contain several component classes (e.g. the sample localization file).
                    var match = Regex.Match(script.text, @"\bclass\s+" + Regex.Escape(type.Name) + @"\b");
                    if (match.Success)
                        matches.Add((script, script.text.Take(match.Index).Count(character => character == '\n') + 1));
                }
            // Do not navigate to an arbitrary file when names are ambiguous.
            return Cache[type] = matches.Count == 1 ? matches[0] : (null, 0);
        }
    }
}
