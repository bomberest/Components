using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
#if UNITY_6000_6_OR_NEWER
    // Help topics are fixed Editor definitions.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal sealed class ComponentsTableHelpWindow : EditorWindow
    {
        private sealed class Topic
        {
            internal readonly string Title;
            internal readonly (string Title, string Text)[] Entries;
            internal CodeExample[] Examples = System.Array.Empty<CodeExample>();
            internal Topic(string title, params (string Title, string Text)[] entries)
            { Title = title; Entries = entries; }
        }

        private sealed class CodeExample
        {
            internal readonly string Title;
            internal readonly string Description;
            internal readonly string Code;
            internal CodeExample(string title, string description, string code)
            { Title = title; Description = description; Code = code; }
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
                ("Calculate selected numbers", "Selection → Math offers Sum, Average, Minimum, Maximum, Median and Count. Select numeric cells, then choose an operation; the table console opens with the result and numeric cell count. Shared values are included. Other types, missing values and non-finite numbers are skipped and counted. Right-click inside a selection for the same Math submenu; outside it, the operation uses only the clicked cell. Asset-row selection alone does not select numeric cells."),
                ("Clear the selection", "Selection → Clear cells clears only cells. Escape clears both cells and asset rows. If search suggestions are open, the first Escape closes them.")),
            new Topic("Editing",
                ("Transform text", "Selection → Text and the cell context menu offer Replace…, Trim and Add prefix and suffix…. Select editable string cells only. Replace finds literal, case-sensitive matches; an empty replacement removes them. Trim removes whitespace at both ends. Prefix and suffix can be applied together. Parameter windows show a preview and keep the original selection; each edit is one Undo step."),
                ("Transform numbers", "Selection → Math also offers Multiply…, Add or subtract…, Clamp…, Round…, Normalize… and Randomize…. Select editable numeric cells only. Parameter windows preview the first three cells and show how many will change. Integer results round to the nearest whole number, with halves away from zero. Existing Min/Range constraints still apply, and invalid batches are cancelled."),
                ("Normalize or randomize", "Normalize works on float/double cells: map minimum and maximum to 0 and 1, or make nonnegative values sum to 100%. Equal values become 0 in range mode. Randomize keeps integer results within the bounds, includes integer endpoints, and applies the same random values shown in the preview. Reroll preview generates another set."),
                ("Edit one cell", "Double-click it, click an already selected cell again, or press F2. Enter or Escape closes the editor; Escape does not undo a value you already changed."),
                ("Apply one value to several cells", "Select cells with the same value type, then use the input below the table and Apply to N cells. Enter from the table focuses this input."),
                ("Move between cells", "Arrow keys move the selection. Tab moves to the next cell. Shift+arrow extends the selected range."),
                ("Edit complex values", "Click Edit… to open arrays and other complex fields in the Inspector pane. Add component creates a component that is missing from that row."),
                ("Open a separate Inspector", "Right-click a name in the Asset column and choose Open in New Inspector. The new window stays bound to the selected rows, or to the clicked asset when at most one row is selected. It uses the assets’ standard Unity inspectors. Custom inspectors without multi-object editing are shown separately for each asset. The pinned Asset column has the same menu."),
                ("Undo or redo", "Use Edit → Undo / Redo, or Unity's usual keyboard shortcuts. Paste and Apply each create one Undo step.")),
            new Topic("Filtering",
                ("Add a filter for quick access", "Open Filters with the rail on the left, then click Add and give the current search a name and an optional group. Type a new group or choose an existing one with the arrow beside Group. File → Save current filter… also opens it. Click a saved filter to apply it; All assets clears the search. Filters are saved locally for this project, available for all asset types and Components fields, and survive Editor restarts."),
                ("Organize filter groups", "Add Group creates an empty group without a search query. Empty groups remain available after moving or deleting their last filter and after Editor restarts. Ungrouped is always visible and cannot be renamed or deleted. Right-click a group to add the current filter there, rename it, duplicate it with all its filters or delete it. Deleting a populated group also deletes its filters; Undo restores the group and its contents together. Duplicating Ungrouped creates a named group, such as Ungrouped (2)."),
                ("Manage saved filters", "Click a group name or its arrow to collapse it. Drag a filter onto another group to move it; hovering over a collapsed group expands it. Drop on All assets to remove its group. Escape cancels a drag; Edit → Undo / Redo or Unity's usual shortcuts undo completed changes. Conflicting names receive (2), (3) and so on when adding, renaming, duplicating or moving. Right-click a saved filter to rename it, duplicate it, move it to a group, update it from the current search, copy its query or delete it. Managing filters keeps the current search. Drag the divider to resize the panel. The left rail or View → Saved filters shows or hides it; the window remembers your choice."),
                ("Find missing required components", "Type is:missing or use Validation → Show rows with missing required components. It keeps only rows missing a component required by a matching requirements profile, including inherited requirements. Combine it with other search terms. Required missing cells have an amber border and an Add required or Repair required button."),
                ("Add all missing requirements", "Use Validation → Add missing required components to visible rows, or choose the selected assets command. New local components use project defaults. Existing components and valid shared links stay unchanged; broken links are replaced with local components. The whole operation can be undone at once. Rows disappear from is:missing as they are repaired."),
                ("Search by name, path or GUID", "Type one or more words, or paste an asset GUID. Full and partial GUIDs work. Every word must match the asset name, path or GUID; letter case does not matter. Combine a GUID with value conditions or is:missing."),
                ("Compare a number", "cost > 20 finds costs above 20. ammo <= 3 finds ammo values of 3 or less. For components with several fields use a short name such as power.min >= 5."),
                ("Find text", "title ~ gun finds text containing gun. title !~ gun excludes it. Use quotes for spaces, for example title ~ \"laser gun\"."),
                ("Match a value", "Use = for an exact match and != to exclude it. The number comparisons are >, >=, < and <=."),
                ("Choose the right field", "Use short names from the suggestions: cost, title, power.min. A component with one comparable field needs only its short name. For several fields, choose one such as power.min. Field names like amount match every component with that field; cost.amount chooses Cost."),
                ("Use suggestions", "Up/Down chooses a suggestion. Enter or Tab inserts it. Escape closes the list.")),
            new Topic("Copy, export & import",
                ("Copy or paste cells", "Ctrl/Cmd+C copies selected cells. Ctrl/Cmd+V pastes. You can also use Edit → Copy / Paste or paste a block copied from Excel."),
                ("Fill a selection", "Copy one value, select several cells, and paste. A copied block starts at the cell you selected first and must fit within the visible table."),
                ("Export selected rows", "File → Export selected rows to TSV file… saves a file for Google Sheets. File → Copy selected rows as TSV copies the same format. Select rows by their asset names; selecting cells alone does not select rows."),
                ("Export the visible table", "File → Export all visible rows to TSV file… saves rows matching the current filter, regardless of selection. Copy all visible rows as TSV copies them instead. Clear search first to export every asset of this type. GUID is the first column; asset references contain GUIDs too."),
                ("Import edited rows", "Keep the header row and GUID column. Use File → Import TSV from clipboard or Import TSV file… after editing in Google Sheets. Row and column order may change. Rows match by GUID, including assets hidden by the current filter. The Asset column is an informational name; subassets also need the exported Local ID."),
                ("Supported TSV values", "Numbers, strings, booleans, enum names and asset reference GUIDs can be imported. An empty reference clears it. Shared values, missing components and complex values such as class instances are ignored. Invalid editable values cancel the entire import; Undo restores a successful import."),
                ("More clipboard options", "Right-click a cell for field, component and shared-link options. Ctrl/Cmd+Shift+V opens Paste Special."),
                ("Check the result", "The bottom bar reports copy, paste and export results. If a paste contains an invalid or read-only target, the whole paste is cancelled.")),
            new Topic("Shared values",
                ("Recognize a shared value", "A small S badge on the right marks a shared value in both Simple view and the full table. It reads from another Components Asset and is read-only here. Hover the badge or cell to see its source."),
                ("Open the source", "Double-click a shared cell to open its source in the Shared Inspector. Changes to that source affect every asset that uses it."),
                ("Choose another source", "Click the S badge in the cell. The picker shows which Components Assets contain the required component and previews their field values. Hover over a preview to read all fields."),
                ("Make the value independent", "Right-click the cell and choose Sharing → Make local copy. The asset then owns its own editable value."),
                ("Repair a broken link", "Broken reference… means the source or its component is missing. Open it to inspect the asset, then choose a valid source or replace the link.")),
            new Topic("Layout",
                ("Choose a color theme", "View → Theme offers VS Code Dark/Light, Dracula, Nord and One Dark. Unity Editor follows Unity's standard colors. The checked theme is active; your choice is saved for this project. The table, Inspector and this guide update immediately."),
                ("Sort rows", "Click ↕ in any heading to sort by that column. Click again to reverse; ↑ and ↓ show the active direction. The default is name order: w 11, w 109, w 111. Numbers in names are compared as numbers. Missing values stay at the bottom; arrays sort by item count."),
                ("Keep a column visible", "Click the pin in its heading. Pinned columns stay on the left while you scroll. Click the pin again to release it, or use Columns → Unpin all columns."),
                ("Scroll sideways", "Use Shift+mouse wheel or a horizontal trackpad gesture. Resize and hide columns using their headings."),
                ("Open the Inspector", "Click the Inspector tab on the right. Drag the divider to resize the pane. Double-click an asset name to inspect only that asset."),
                ("Choose what to inspect", "Inspector edits selected asset rows. Shared Inspector edits the shared source. Clicking a cell points the pane at that component without opening the pane."),
                ("Read the bottom bar", "It shows visible/total assets, selected rows, selected cells and the latest operation message. Hover a shortened message to read it in full.")),
            new Topic("Extensions",
                ("Where to put the code", "Save the first example as Assets/Editor/MyTableCommands.cs, outside the plugin. If you use an asmdef, make it Editor-only and reference Anvelop.Components.Editor. Snippets go inside Register(); example 7 is a separate script. Each path and toolbar ID must be unique. Lower priority numbers appear first; toolbar buttons appear to the left of Simple view."),
                ("Add operations to both cell menus", "RegisterCellCommand(\"Math/My operation\", ...) adds Selection → Math → My operation and Math → My operation in the cell context menu. The path is relative to Selection. A right-click inside the selected cells uses the entire selection; outside it uses only that cell. Commands are disabled without cells; your validator can restrict types or require editable values. Set refreshAfterExecute: false for reports. Dispose the handle to remove both menu items."))
            {
                Examples = new[]
                {
                    new CodeExample("1. Complete script: LogSum in both menus and the toolbar", "Select numeric cells, then use Selection → Math → My LogSum, right-click → Math → My LogSum, or the Sum button. The table console opens with the sum. Shared values are included; other types are ignored. Actions are disabled when no numeric cells are selected. InitializeOnLoadMethod restores them after recompilation.", @"using System.Linq;
using Anvelop.Components.Editor;
using UnityEditor;
using UnityEngine;

public static class MyTableCommands
{
    [InitializeOnLoadMethod]
    private static void Register()
    {
        ComponentsTableExtensions.RegisterCellCommand(
            ""Math/My LogSum"", LogSum,
            context => context.SelectedCells.Any(
                cell => cell.TryGetNumber(out _)),
            refreshAfterExecute: false);

        ComponentsTableExtensions.RegisterToolbarButton(
            ""MyTools.Sum"", ""Sum"", LogSum,
            context => context.SelectedCells.Any(
                cell => cell.TryGetNumber(out _)),
            tooltip: ""Sum selected numeric cells"");
    }

    private static void LogSum(ComponentsTableContext context)
    {
        double sum = 0;
        foreach (var cell in context.SelectedCells)
            if (cell.TryGetNumber(out var value)) sum += value;
        context.ShowConsole();
        context.Log($""Selected sum: {sum}"");
    }
}"),
                    new CodeExample("2. Select asset rows in Unity", "Works with selected asset rows, rather than selected cells. This adds a submenu under Tools and disables the action when no rows are selected.", @"ComponentsTableExtensions.Register(
    ""Tools/My selection/Select in Unity"",
    context => Selection.objects = context.SelectedAssets.ToArray(),
    validate: context => context.SelectedAssets.Count > 0,
    priority: 10);"),
                    new CodeExample("3. Report GUIDs of filtered rows", "VisibleAssets follows the current search filter; Assets contains all rows. This action logs each visible asset's GUID and path without requiring a selection.", @"ComponentsTableExtensions.Register(
    ""Tools/My reports/Visible GUIDs"",
    context =>
    {
        foreach (var asset in context.VisibleAssets)
        {
            var path = AssetDatabase.GetAssetPath(asset);
            var guid = AssetDatabase.AssetPathToGUID(path);
            Debug.Log($""{guid}  {path}"", asset);
        }
    },
    validate: context => context.VisibleAssets.Count > 0);"),
                    new CodeExample("4. Increment selected integer cells", "Select editable int cells, then run Selection → My increment integers. The whole edit is one Undo step. SetSelectedValues returns an error string if validation rejects the edit; no partial changes are applied.", @"ComponentsTableExtensions.Register(
    ""Selection/My increment integers"",
    context =>
    {
        var error = context.SetSelectedValues(cell =>
        {
            cell.TryGetValue(out var value);
            return checked((int)value + 1);
        });
        if (error != null) Debug.LogWarning(error);
    },
    validate: context => context.SelectedCells.Count > 0
        && context.SelectedCells.All(cell =>
            cell.CanEdit && cell.ValueType == typeof(int)));"),
                    new CodeExample("5. Set selected float cells to zero", "Adds a toolbar button for editable float cells. Return a float (0f), preserving the value type. Shared cells are read-only and Min/Range constraints still apply.", @"ComponentsTableExtensions.RegisterToolbarButton(
    ""MyTools.ZeroFloats"", ""Zero floats"",
    context =>
    {
        var error = context.SetSelectedValues(cell => 0f);
        if (error != null) Debug.LogWarning(error);
    },
    validate: context => context.SelectedCells.Count > 0
        && context.SelectedCells.All(cell =>
            cell.CanEdit && cell.ValueType == typeof(float)),
    priority: 20,
    tooltip: ""Set selected float cells to zero (Undo available)"");"),
                    new CodeExample("6. Refresh values or rescan assets", "Use Refresh() after external value changes and Refresh(true) after creating or deleting assets. Commands already refresh values after execution. Direct edits must record Undo or use SerializedObject; reading the selection does not modify it.", @"ComponentsTableExtensions.RegisterToolbarButton(
    ""MyTools.Rescan"", ""Rescan assets"",
    context => context.Refresh(true),
    tooltip: ""Rescan newly created or deleted assets"");

ComponentsTableExtensions.Register(
    ""Tools/My reports/Table counts"",
    context => Debug.Log(
        $""All: {context.Assets.Count}, "" +
        $""Visible: {context.VisibleAssets.Count}, "" +
        $""Selected rows: {context.SelectedAssets.Count}, "" +
        $""Selected cells: {context.SelectedCells.Count}""));"),
                    new CodeExample("7. Register and remove a temporary extension", "Save this as a separate Editor script. Remove demo disposes both registration handles and updates all open tables. Recompilation registers the demo again.", @"using System;
using Anvelop.Components.Editor;
using UnityEditor;
using UnityEngine;

public static class TemporaryTableCommands
{
    private static IDisposable menu;
    private static IDisposable button;

    [InitializeOnLoadMethod]
    private static void Register()
    {
        menu = ComponentsTableExtensions.Register(
            ""Tools/Temporary/Log row count"",
            context => Debug.Log(context.VisibleAssets.Count));
        button = ComponentsTableExtensions.RegisterToolbarButton(
            ""MyTools.RemoveDemo"", ""Remove demo"",
            context =>
            {
                menu.Dispose();
                button.Dispose();
            });
    }
}"),
                    new CodeExample("8. Cell operation: numeric range", "Adds Math → My range to both menus. The range is max minus min. Shared values are read, nonnumeric and non-finite values are ignored, and the command does not refresh assets because it only reads them.", @"ComponentsTableExtensions.RegisterCellCommand(
    ""Math/My range"",
    context =>
    {
        var values = context.SelectedCells
            .Select(cell => cell.TryGetNumber(out var value)
                ? value : double.NaN)
            .Where(value => !double.IsNaN(value)
                && !double.IsInfinity(value)).ToArray();
        if (values.Length == 0) return;
        var range = values.Max() - values.Min();
        context.ShowConsole();
        context.Log($""Range: {range} ({values.Length} numeric cells)"");
    },
    validate: context => context.SelectedCells.Any(cell =>
        cell.TryGetNumber(out var value) && !double.IsNaN(value)
            && !double.IsInfinity(value)),
    refreshAfterExecute: false);"),
                    new CodeExample("9. Cell operation: double float values", "Adds My tools → Double floats to both menus. Only editable float cells enable the command. The whole edit is one Undo step; constraints and read-only shared fields are still enforced.", @"ComponentsTableExtensions.RegisterCellCommand(
    ""My tools/Double floats"",
    context =>
    {
        var error = context.SetSelectedValues(cell =>
        {
            cell.TryGetValue(out var value);
            return (float)value * 2f;
        });
        if (error != null) context.Log(error, LogType.Warning);
    },
    validate: context => context.SelectedCells.All(cell =>
        cell.CanEdit && cell.ValueType == typeof(float)));")
                }
            },
            new Topic("Console",
                ("Show, hide and resize", "Click Console in the bottom status bar or use View → Console. The × button closes the panel without clearing messages. Drag the handle above the console toolbar to change its height. The bottom button shows the message count even while hidden. Height and visibility are remembered for this project."),
                ("Read message types", "Unity's log, warning and error icons mark each row. The counters on the toolbar show how many messages of each type are stored. Exceptions and asserts count as errors. Clear and Copy are on the left; Settings and × are on the right."),
                ("Console settings", "Settings → Show timestamps displays or hides the local time of each message. Enable Show console on log to open the panel automatically on new output; it is off by default. Both settings are saved for this project. Clear removes messages from this table window only."),
                ("Follow new output", "The first message appears at the bottom. New messages appear below it and move older messages upward. When the scrollbar is at the bottom, new messages stay in view. Scroll up to read older output without being moved by incoming messages. Return to the bottom to resume following. Messages can span multiple lines."),
                ("Select and copy text", "Drag across message text to select it, then use Ctrl/Cmd+C or Copy selected text in its context menu. Copy in the console toolbar and right-click → Copy message copy the entire selected message, including all lines, without the timestamp."),
                ("Output from extensions", "Use context.Log(message) or context.Log(message, LogType.Warning/Error) inside a menu or toolbar callback. Messages belong to the table window used. Show console on log controls automatic opening; context.ShowConsole() opens it explicitly. context.ClearConsole() clears it. The same methods are public on ComponentsTableWindow. Call them on Unity's main thread."))
            {
                Examples = new[]
                {
                    new CodeExample("Example: write to the table console", "Add this inside Register() from the Extensions examples. This writes to the table console; Debug.Log writes to Unity's Console instead.", @"ComponentsTableExtensions.Register(
    ""Tools/My reports/Selection count"",
    context =>
    {
        context.ShowConsole();
        context.Log($""Selected rows: {context.SelectedAssets.Count}"");
        context.Log(
            $""Selected cells: {context.SelectedCells.Count}"");
    });")
                }
            }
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
            foreach (var example in Topics[index].Examples)
            {
                var section = ComponentsEditorUI.Section(example.Title);
                section.Add(ComponentsEditorUI.Text(example.Description));
                var copy = ComponentsEditorUI.Button("Copy code", () => EditorGUIUtility.systemCopyBuffer = example.Code);
                copy.AddToClassList("acmp-help-copy-code");
                section.Add(copy);
                var code = new TextField { multiline = true, isReadOnly = true, value = example.Code };
                code.AddToClassList("acmp-help-code");
                section.Add(code);
                _content.Add(section);
            }
            _content.scrollOffset = Vector2.zero;
        }
    }
}
