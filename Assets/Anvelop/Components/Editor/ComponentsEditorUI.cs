using System;
using System.IO;
using UnityEditor;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    internal static class ComponentsEditorUI
    {
        internal const string Prefix = "acmp-";
        private static StyleSheet styleSheet;

        internal static void ApplyTheme(VisualElement root)
        {
            root.AddToClassList(Prefix + "root");
            root.EnableInClassList(Prefix + "dark", EditorGUIUtility.isProSkin);
            root.EnableInClassList(Prefix + "light", !EditorGUIUtility.isProSkin);

            if (styleSheet == null)
            {
                foreach (var guid in AssetDatabase.FindAssets("ComponentsEditorUI t:MonoScript"))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    if (Path.GetFileName(path) != "ComponentsEditorUI.cs") continue;
                    var sheetPath = Path.GetDirectoryName(path)?.Replace('\\', '/') + "/ComponentsEditor.uss";
                    styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(sheetPath);
                    if (styleSheet != null) break;
                }
            }

            if (styleSheet != null && !root.styleSheets.Contains(styleSheet))
                root.styleSheets.Add(styleSheet);
        }

        internal static VisualElement Header(string title, string description)
        {
            var header = new VisualElement();
            header.AddToClassList(Prefix + "header");
            header.Add(Text("ANVELOP / COMPONENTS", Prefix + "brand"));
            header.Add(Text(title, Prefix + "title"));
            if (!string.IsNullOrEmpty(description))
                header.Add(Text(description, Prefix + "description"));
            return header;
        }

        internal static VisualElement Section(string title = null)
        {
            var section = new VisualElement();
            section.AddToClassList(Prefix + "section");
            if (!string.IsNullOrEmpty(title))
                section.Add(Text(title, Prefix + "section-title"));
            return section;
        }

        internal static Label Text(string value, string className = null)
        {
            var label = new Label(value);
            label.AddToClassList(Prefix + "text");
            if (!string.IsNullOrEmpty(className)) label.AddToClassList(className);
            return label;
        }

        internal static Button Button(string text, Action clicked, bool primary = false)
        {
            var button = new Button(clicked) { text = text };
            button.AddToClassList(Prefix + "button");
            if (primary) button.AddToClassList(Prefix + "primary");
            return button;
        }
    }
}
