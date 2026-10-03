using System;
using System.IO;
using System.Linq;
using UnityEditor.UIElements;
using UnityEditor;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
#if UNITY_6000_6_OR_NEWER
    // Shared Editor styles remain in use by open windows during Play mode.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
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

        internal static void AddTableButton(VisualElement actions, SerializedObject serialized, string path)
        {
            if (!(serialized.targetObject is UnityEngine.ScriptableObject)) return;
            var button = Button("Table", () => ComponentsTableWindow.OpenFor(serialized.targetObjects, path));
            button.name = "openTable";
            button.tooltip = "View assets of this type in a table and edit selected rows together";
            button.AddToClassList("acmp-header-button");
            actions.Add(button);
        }

        /// <summary>
        /// Shared-source actions for a component. Hosts that show the source themselves
        /// pass <paramref name="openSource"/>; everyone else opens it in Unity.
        /// </summary>
        internal static ToolbarMenu SharedMenu(SerializedObject serialized, string path, Type type,
            ComponentsAsset[] sources, bool mixed = false, Action<ComponentsAsset, Type> openSource = null)
        {
            var unique = sources.Where(source => source != null).Distinct().ToArray();
            var menu = new ToolbarMenu { text = mixed ? "Mixed" : "Shared", name = "sharedActions" };
            menu.AddToClassList("acmp-shared-menu");
            menu.tooltip = (mixed ? "Includes shared values · Read only" : "Shared · Read only")
                + "\n" + (unique.Length > 0 ? string.Join("\n", unique.Select(source => source.name)) : "Missing source");
            foreach (var source in unique)
                menu.menu.AppendAction(unique.Length == 1 ? "Open source" : "Open source/" + source.name,
                    _ =>
                    {
                        if (openSource != null) openSource(source, type);
                        else { Selection.activeObject = source; EditorGUIUtility.PingObject(source); }
                    });
            var status = type != null && path != null ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled;
            menu.menu.AppendAction("Change source…", _ => ComponentPickerWindow.ShowReference(serialized, path, type, unique.FirstOrDefault()), status);
            menu.menu.AppendAction("Make local copy", _ => ComponentEditorOperations.MakeLocal(serialized.targetObjects, path, type), status);
            return menu;
        }

        internal static void AddSharingMenu(VisualElement row, SerializedObject serialized, string path, Type type)
        {
            row.AddManipulator(new ContextualMenuManipulator(evt =>
            {
                evt.menu.AppendAction("Use shared asset…", _ => ComponentPickerWindow.ShowReference(serialized, path, type));
                evt.menu.AppendAction("Make local copy", _ => ComponentEditorOperations.MakeLocal(serialized.targetObjects, path, type));
            }));
        }

        internal static void AddComponentMenu(VisualElement row, Type type, ComponentRequirementsProfile profile = null)
        {
            row.tooltip = type.FullName + "\nRight-click for script and requirement navigation.";
            row.AddManipulator(new ContextualMenuManipulator(evt =>
            {
                var source = ComponentSourceNavigation.Find(type);
                evt.menu.AppendAction("Open component script", _ => AssetDatabase.OpenAsset(source.script, source.line),
                    source.script != null ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
                if (profile == null) return;
                foreach (var requirement in profile.GetRequirements(out _))
                {
                    if (ComponentRequirementsProfile.ResolveType(requirement.TypeName) != type) continue;
                    var definition = requirement.Source;
                    evt.menu.AppendAction("Requirement / " + definition.name, _ =>
                    {
                        Selection.activeObject = definition;
                        EditorGUIUtility.PingObject(definition);
                    });
                }
            }));
        }
    }
}
