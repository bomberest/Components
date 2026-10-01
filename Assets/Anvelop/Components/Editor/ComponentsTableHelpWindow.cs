using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    internal sealed class ComponentsTableHelpWindow : EditorWindow
    {
        private sealed class Topic
        {
            internal readonly string Title;
            internal readonly (string Title, string Text)[] Entries;
            internal Topic(string title, params (string Title, string Text)[] entries)
            { Title = title; Entries = entries; }
        }

        private static readonly Topic[] Topics =
        {
            new Topic("Quick start",
                ("1. Choose your assets", "Asset type chooses which assets appear in the table. Each row is one asset; each column is a component field."),
                ("2. Find the rows you need", "Type an asset name, path or GUID in the search field. Partial matches work too. The bottom bar shows how many rows match."),
                ("3. Edit one value", "Double-click a cell or select it and press F2. Enter or Escape closes its editor. Use Edit → Undo to undo a change."),
                ("4. Edit several values", "Select cells of the same value type. Enter a value in the bar below the table, then click Apply to N cells."),
                ("Keep scrolling fast", "Leave Simple view enabled for large tables. It shows lightweight previews and opens a full editor only when you edit a cell. The yellow button means it is on."),
                ("Preview colors", "In Simple view, colors fill the cell width. The checkerboard shows transparency. Hover for RGBA values; double-click or F2 opens the color editor.")),
            new Topic("Selection",
                ("Select cells", "Click a cell. Ctrl/Cmd-click adds or removes a cell. Shift-click selects a range; dragging selects a rectangle."),
                ("Select a whole field", "Click its column heading, or select a cell and choose Selection → Select column."),
                ("Select asset rows", "Click an asset name or drag through the Asset column to select a range of rows. Ctrl/Cmd-drag adds the range to existing selection. Hold near the top or bottom edge to scroll. Ctrl/Cmd-click adds rows; Shift-click selects a range. Click the Asset heading to select all visible rows."),
                ("Use the Selection menu", "All assets selects every visible row. No assets clears the selection. Invert assets swaps selected and unselected rows. Select in Project highlights selected assets in Unity."),
                ("Clear the selection", "Selection → Clear cells clears only cells. Escape clears both cells and asset rows. If search suggestions are open, the first Escape closes them.")),
            new Topic("Editing",
                ("Edit one cell", "Double-click it, click an already selected cell again, or press F2. Enter or Escape closes the editor; Escape does not undo a value you already changed."),
                ("Apply one value to several cells", "Select cells with the same value type, then use the input below the table and Apply to N cells. Enter from the table focuses this input."),
                ("Move between cells", "Arrow keys move the selection. Tab moves to the next cell. Shift+arrow extends the selected range."),
                ("Edit complex values", "Click Edit… to open arrays and other complex fields in the Inspector pane. Add component creates a component that is missing from that row."),
                ("Open a separate Unity Inspector", "Right-click a name in the Asset column and choose Open in New Inspector. With several selected rows, it opens a Unity Inspector locked to the full selection for multi-object editing. Otherwise it opens the clicked asset. The pinned Asset column has the same menu."),
                ("Undo or redo", "Use Edit → Undo / Redo, or Unity's usual keyboard shortcuts. Paste and Apply each create one Undo step.")),
            new Topic("Filtering",
                ("Find missing required components", "Type is:missing or use Validation → Show rows with missing required components. It keeps only rows missing a component required by a matching requirements profile, including inherited requirements. Combine it with other search terms. Required missing cells have an amber border and an Add required or Repair required button."),
                ("Add all missing requirements", "Use Validation → Add missing required components to visible rows, or choose the selected assets command. New local components use project defaults. Existing components and valid shared links stay unchanged; broken links are replaced with local components. The whole operation can be undone at once. Rows disappear from is:missing as they are repaired."),
                ("Search by name, path or GUID", "Type one or more words, or paste an asset GUID. Full and partial GUIDs work. Every word must match the asset name, path or GUID; letter case does not matter. Combine a GUID with value conditions or is:missing."),
                ("Compare a number", "cost > 20 finds costs above 20. ammo <= 3 finds ammo values of 3 or less. For components with several fields use a short name such as power.min >= 5."),
                ("Find text", "title ~ gun finds text containing gun. title !~ gun excludes it. Use quotes for spaces, for example title ~ \"laser gun\"."),
                ("Match a value", "Use = for an exact match and != to exclude it. The number comparisons are >, >=, < and <=."),
                ("Choose the right field", "Use short names from the suggestions: cost, title, power.min. A component with one comparable field needs only its short name. For several fields, choose one such as power.min. Field names like amount match every component with that field; cost.amount chooses Cost."),
                ("Use suggestions", "Up/Down chooses a suggestion. Enter or Tab inserts it. Escape closes the list.")),
            new Topic("Copy & export",
                ("Copy or paste cells", "Ctrl/Cmd+C copies selected cells. Ctrl/Cmd+V pastes. You can also use Edit → Copy / Paste or paste a block copied from Excel."),
                ("Fill a selection", "Copy one value, select several cells, and paste. A copied block starts at the cell you selected first and must fit within the visible table."),
                ("Export selected rows", "File → Export selected rows as TSV copies the selected asset rows, including column headings. Select rows by their asset names; selecting cells alone does not select rows."),
                ("Export the visible table", "File → Export all visible rows as TSV copies every row matching the current filter, regardless of selection. Clear search first to export every asset of this type. Paste the result into Excel or another spreadsheet."),
                ("More clipboard options", "Right-click a cell for field, component and shared-link options. Ctrl/Cmd+Shift+V opens Paste Special."),
                ("Check the result", "The bottom bar reports copy, paste and export results. If a paste contains an invalid or read-only target, the whole paste is cancelled.")),
            new Topic("Shared values",
                ("Recognize a shared value", "A shared cell reads its value from another Components Asset. It is read-only in this table. Hover the cell to see its source."),
                ("Open the source", "Double-click a shared cell to open its source in the Shared Inspector. Changes to that source affect every asset that uses it."),
                ("Choose another source", "Click ⇄ in the cell. The picker shows which Components Assets contain the required component and previews their field values. Hover over a preview to read all fields."),
                ("Make the value independent", "Right-click the cell and choose Sharing → Make local copy. The asset then owns its own editable value."),
                ("Repair a broken link", "Broken reference… means the source or its component is missing. Open it to inspect the asset, then choose a valid source or replace the link.")),
            new Topic("Layout",
                ("Choose a color theme", "View → Theme offers VS Code Dark/Light, Dracula, Nord and One Dark. Unity Editor follows Unity's standard colors. The checked theme is active; your choice is saved for this project. The table, Inspector and this guide update immediately."),
                ("Sort rows", "Click ↕ in any heading to sort by that column. Click again to reverse; ↑ and ↓ show the active direction. The default is name order: w 11, w 109, w 111. Numbers in names are compared as numbers. Missing values stay at the bottom; arrays sort by item count."),
                ("Keep a column visible", "Click the pin in its heading. Pinned columns stay on the left while you scroll. Click the pin again to release it, or use Columns → Unpin all columns."),
                ("Scroll sideways", "Use Shift+mouse wheel or a horizontal trackpad gesture. Resize and hide columns using their headings."),
                ("Open the Inspector", "Click the Inspector tab on the right. Drag the divider to resize the pane. Double-click an asset name to inspect only that asset."),
                ("Choose what to inspect", "Inspector edits selected asset rows. Shared Inspector edits the shared source. Clicking a cell points the pane at that component without opening the pane."),
                ("Read the bottom bar", "It shows visible/total assets, selected rows, selected cells and the latest operation message. Hover a shortened message to read it in full."))
        };

        [SerializeField] private int _topic;
        private readonly List<Button> _buttons = new List<Button>();
        private ScrollView _content;

        internal static void Open() => GetWindow<ComponentsTableHelpWindow>(true, "Table help", true);

        private void OnEnable()
        {
            ComponentsTableThemes.Changed += ThemeChanged;
            minSize = new Vector2(560, 400);
            if (position.width < minSize.x || position.height < minSize.y)
                position = new Rect(position.x, position.y, 720, 600);
        }

        private void OnDisable() => ComponentsTableThemes.Changed -= ThemeChanged;
        private void ThemeChanged() => ComponentsTableThemes.Apply(rootVisualElement);

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear(); _buttons.Clear();
            ComponentsTableThemes.Apply(root);
            root.AddToClassList("acmp-table-help-window");
            root.Add(ComponentsEditorUI.Header("Asset table guide", "Choose a topic on the left. You can keep this window open while working."));
            var body = new VisualElement(); body.AddToClassList("acmp-help-body");
            var navigation = new VisualElement { name = "helpTopics" };
            navigation.AddToClassList("acmp-help-navigation");
            for (var i = 0; i < Topics.Length; i++)
            {
                var index = i;
                var button = ComponentsEditorUI.Button(Topics[i].Title, () => ShowTopic(index));
                button.AddToClassList("acmp-help-topic");
                _buttons.Add(button); navigation.Add(button);
            }
            _content = new ScrollView(ScrollViewMode.Vertical) { name = "helpContent" };
            _content.AddToClassList("acmp-help-content");
            body.Add(navigation); body.Add(_content); root.Add(body);
            var shortcuts = ComponentsEditorUI.Text("Shortcuts: use Cmd on macOS, Ctrl on Windows or Linux.", "acmp-muted");
            shortcuts.AddToClassList("acmp-help-footer"); root.Add(shortcuts);
            ShowTopic(Mathf.Clamp(_topic, 0, Topics.Length - 1));
        }

        private void ShowTopic(int index)
        {
            _topic = index;
            for (var i = 0; i < _buttons.Count; i++)
                _buttons[i].EnableInClassList("acmp-help-topic-active", i == index);
            _content.Clear();
            var title = ComponentsEditorUI.Text(Topics[index].Title);
            title.AddToClassList("acmp-help-title"); _content.Add(title);
            foreach (var entry in Topics[index].Entries)
            {
                var section = ComponentsEditorUI.Section(entry.Title);
                section.Add(ComponentsEditorUI.Text(entry.Text)); _content.Add(section);
            }
            _content.scrollOffset = Vector2.zero;
        }
    }
}
