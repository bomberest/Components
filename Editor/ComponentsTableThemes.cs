using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
#if UNITY_6000_6_OR_NEWER
    // Theme definitions, styles and live window subscriptions have Editor-session lifetime.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static class ComponentsTableThemes
    {
        internal sealed class Theme
        {
            internal readonly string Id;
            internal readonly string Label;
            internal readonly bool Light;
            internal string ClassName => "acmp-theme-" + Id;
            internal Theme(string id, string label, bool light = false)
            { Id = id; Label = label; Light = light; }
        }

        internal const string MenuPrefix = "View/Theme/";
        internal static readonly Theme[] Choices =
        {
            new Theme("unity", "Unity Editor"),
            new Theme("vscode-dark", "VS Code Dark"),
            new Theme("vscode-light", "VS Code Light", true),
            new Theme("dracula", "Dracula"),
            new Theme("nord", "Nord"),
            new Theme("one-dark", "One Dark")
        };
        internal static string PreferenceKey => "Anvelop.Components.Table.Theme." + Application.dataPath;
        internal static event Action Changed;
        private static StyleSheet styleSheet;

        internal static Theme Current
        {
            get
            {
                var id = EditorPrefs.GetString(PreferenceKey, "unity");
                foreach (var theme in Choices) if (theme.Id == id) return theme;
                return Choices[0];
            }
        }

        internal static void Set(string id)
        {
            Theme selected = null;
            foreach (var theme in Choices) if (theme.Id == id) { selected = theme; break; }
            if (selected == null) throw new ArgumentException("Unknown table theme: " + id, nameof(id));
            if (Current.Id == id) return;
            EditorPrefs.SetString(PreferenceKey, id);
            Changed?.Invoke();
        }

        internal static void Apply(VisualElement root)
        {
            ComponentsEditorUI.ApplyTheme(root);
            var selected = Current;
            var custom = selected.Id != "unity";
            root.EnableInClassList("acmp-table-themed", custom);
            foreach (var theme in Choices) root.EnableInClassList(theme.ClassName, theme == selected);
            var dark = custom ? !selected.Light : EditorGUIUtility.isProSkin;
            root.EnableInClassList("acmp-dark", dark);
            root.EnableInClassList("acmp-light", !dark);
            if (!custom)
            {
                if (styleSheet != null && root.styleSheets.Contains(styleSheet)) root.styleSheets.Remove(styleSheet);
                return;
            }
            if (styleSheet == null)
                foreach (var guid in AssetDatabase.FindAssets("ComponentsTableThemes t:MonoScript"))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    if (Path.GetFileName(path) != "ComponentsTableThemes.cs") continue;
                    styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(Path.GetDirectoryName(path)?.Replace('\\', '/') + "/ComponentsTableThemes.uss");
                    if (styleSheet != null) break;
                }
            if (styleSheet != null && !root.styleSheets.Contains(styleSheet)) root.styleSheets.Add(styleSheet);
        }
    }
}
