using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        private Toolbar _menuBar;
        private VisualElement _menuTools;
        private VisualElement _extensionToolbar;
        private readonly Dictionary<Button, ComponentsTableExtensions.Command> _toolbarButtons = new Dictionary<Button, ComponentsTableExtensions.Command>();
        internal static readonly HashSet<string> BuiltInMenuPaths = new HashSet<string>(new[]
        {
            "File/Refresh", "File/Copy selected rows as TSV", "File/Copy all visible rows as TSV", "File/Export selected rows to TSV file…", "File/Export all visible rows to TSV file…", "File/Import TSV from clipboard", "File/Import TSV file…", "Edit/Undo", "Edit/Redo", "Edit/Copy", "Edit/Paste",
            "Selection/All assets", "Selection/No assets", "Selection/Invert assets", "Selection/Clear cells",
            "Selection/Select in Project", "Selection/Duplicate assets", "Selection/Rename…", "Selection/Delete assets…", "Selection/Select column", "Columns/Visible columns…", "Columns/Unpin all columns", "Columns/Component order…", "View/Console", "View/Saved filters", "File/Save current filter…", "Help/Table controls",
            "Tabs/Show tab bar", "Tabs/Tab width…", "Tabs/New tab", "Tabs/Rename tab…", "Tabs/Close tab", "View/Texture size slider", "View/Zoom slider", "View/Highlight system components"
        }.Concat(BuiltInCellCommands().Select(command => command.Path))
            .Concat(new[] { 80, 90, 100, 110, 120 }.Select(percent => "View/Zoom/" + percent + "%"))
            .Concat(new[] { "Left", "Center", "Right" }.Select(alignment => "View/Cell alignment/" + alignment))
            .Concat(new[] { 0, 20, 30, 40, 60, 80, 100, 120, 160, 200 }.Select(size => "View/Texture size/" + size + " px"))
            .Concat(new[] { MissingRequiredMenuPath, AddMissingVisibleMenuPath, AddMissingSelectedMenuPath }).Concat(ComponentsTableThemes.Choices.Select(theme => ComponentsTableThemes.MenuPrefix + theme.Label)));

        /// <summary>Capture this window's current rows and cell selection for an editor extension.</summary>
        public ComponentsTableContext GetContext() => new ComponentsTableContext(this, AssetType, _containerPath,
            _assets, _visible, _selected, _selectedCells);

        internal void RefreshFromExtension(bool rescan) => QueueRefresh(rescan);

        private IEnumerable<ComponentsTableExtensions.Command> BuiltInCommands()
        {
            yield return new ComponentsTableExtensions.Command("File/Refresh", _ => Refresh(true, true), null, 0, section: "refresh");
            yield return new ComponentsTableExtensions.Command("File/Save current filter…", _ => EditSavedFilter(), _ => CanSaveCurrentFilter, 5, false, "filters");
            yield return new ComponentsTableExtensions.Command("File/Export selected rows to TSV file…", _ => ExportRows(true, true),
                context => context.SelectedAssets.Any(asset => context.VisibleAssets.Contains(asset)), 10, false, "export");
            yield return new ComponentsTableExtensions.Command("File/Export all visible rows to TSV file…", _ => ExportRows(false, true),
                context => context.VisibleAssets.Count > 0, 11, false, "export");
            yield return new ComponentsTableExtensions.Command("File/Copy selected rows as TSV", _ => ExportRows(true),
                context => context.SelectedAssets.Any(asset => context.VisibleAssets.Contains(asset)), 12, false, "tsvClipboard");
            yield return new ComponentsTableExtensions.Command("File/Copy all visible rows as TSV", _ => ExportRows(false),
                context => context.VisibleAssets.Count > 0, 13, false, "tsvClipboard");
            yield return new ComponentsTableExtensions.Command("File/Import TSV from clipboard", _ => ImportTsv(EditorGUIUtility.systemCopyBuffer),
                context => context.AssetType != null && !string.IsNullOrWhiteSpace(EditorGUIUtility.systemCopyBuffer), 20, false, "import");
            yield return new ComponentsTableExtensions.Command("File/Import TSV file…", _ => ImportTsvFile(),
                context => context.AssetType != null, 21, false, "import");
            yield return new ComponentsTableExtensions.Command("Edit/Undo", _ => Undo.PerformUndo(), null, 0, section: "history");
            yield return new ComponentsTableExtensions.Command("Edit/Redo", _ => Undo.PerformRedo(), null, 1, section: "history");
            yield return new ComponentsTableExtensions.Command("Edit/Copy", _ => CopyCells(), context => context.SelectedCells.Count > 0, 10, section: "clipboard");
            yield return new ComponentsTableExtensions.Command("Edit/Paste", _ => PasteCells(), context => context.SelectedCells.Count > 0, 11, section: "clipboard");
            yield return new ComponentsTableExtensions.Command("Selection/All assets", _ => SetSelection(_visible), context => context.VisibleAssets.Count > 0, 0, section: "rows");
            yield return new ComponentsTableExtensions.Command("Selection/No assets", _ => SetSelection(Array.Empty<Object>()), context => context.SelectedAssets.Count > 0, 1, section: "rows");
            yield return new ComponentsTableExtensions.Command("Selection/Invert assets", _ => SetSelection(_visible.Where(asset => !_selected.Contains(asset)).ToArray()), context => context.VisibleAssets.Count > 0, 2, section: "rows");
            yield return new ComponentsTableExtensions.Command("Selection/Clear cells", _ => { _selectedCells.Clear(); UpdateCellSelection(); }, context => context.SelectedCells.Count > 0, 10, section: "cells");
            yield return new ComponentsTableExtensions.Command("Selection/Select column", _ => SelectCellColumn(), context => context.SelectedCells.Count > 0, 11, section: "cells");
            foreach (var command in BuiltInCellCommands()) yield return command;
            yield return new ComponentsTableExtensions.Command("Selection/Select in Project", _ => Selection.objects = _selected.ToArray(), context => context.SelectedAssets.Count > 0, 20, section: "project");
            yield return new ComponentsTableExtensions.Command("Selection/Duplicate assets", context => DuplicateAssets(context.SelectedAssets),
                context => CanDuplicateAssets(context.SelectedAssets), 21, false, "project");
            yield return new ComponentsTableExtensions.Command("Selection/Rename…", context => OpenAssetAction(context.SelectedAssets, ComponentTableAssetAction.Rename),
                context => context.SelectedAssets.Count == 1 && ComponentTableAssetActions.CanModify(context.SelectedAssets), 22, false, "project");
            yield return new ComponentsTableExtensions.Command("Selection/Delete assets…", context => OpenAssetAction(context.SelectedAssets, ComponentTableAssetAction.Delete),
                context => ComponentTableAssetActions.CanModify(context.SelectedAssets), 30, false, "delete");
            yield return new ComponentsTableExtensions.Command("Columns/Visible columns…", _ => ShowColumnVisibilityPopup(_menuBar.Q<ToolbarMenu>("tableMenu:Columns").worldBound),
                _ => _table != null && _table.columns.Count > 0, 0, false, "visibility");
            yield return new ComponentsTableExtensions.Command("Columns/Unpin all columns", _ => ClearColumnPins(), _ => _pinAssetNames || _pinnedColumnKeys.Count > 0, 1, section: "pins");
            yield return new ComponentsTableExtensions.Command("Columns/Component order…", _ => ComponentOrderWindow.OpenWindow(), null, 2, false, "order");
            yield return new ComponentsTableExtensions.Command("View/Console", _ => ShowConsole(!_showConsole), null, 0, false, "panels");
            yield return new ComponentsTableExtensions.Command("View/Saved filters", _ => SetSavedFiltersVisible(!_showSavedFilters), null, 1, false, "panels");
            foreach (var command in TablePresentationCommands()) yield return command;
            yield return new ComponentsTableExtensions.Command("Tabs/Show tab bar", _ => SetViewTabsVisible(!_showViewTabs), null, 0, false, "panel");
            yield return new ComponentsTableExtensions.Command("Tabs/Tab width…", _ => ShowViewTabWidth(), null, 1, false, "panel");
            yield return new ComponentsTableExtensions.Command("Tabs/New tab", _ => DuplicateView(ActiveView), _ => ActiveView != null, 10, false, "tabs");
            yield return new ComponentsTableExtensions.Command("Tabs/Rename tab…", _ => RenameActiveView(), _ => ActiveView != null, 11, false, "tabs");
            yield return new ComponentsTableExtensions.Command("Tabs/Close tab", _ => CloseView(ActiveView), _ => _views?.Tabs.Count > 1, 12, false, "tabs");
            if (_views != null)
                foreach (var view in _views.Tabs)
                    yield return new ComponentsTableExtensions.Command("Tabs/Switch to/" + view.Name, _ => SwitchView(view), null, 20 + _views.Tabs.IndexOf(view), false, "switch");
            yield return new ComponentsTableExtensions.Command(MissingRequiredMenuPath, _ => AddMissingRequiredFilter(),
                context => context.AssetType != null, 0, false, "filter");
            yield return new ComponentsTableExtensions.Command(AddMissingVisibleMenuPath, context => AddMissingRequiredComponents(context.VisibleAssets),
                context => CanAddMissingRequiredComponents(context.VisibleAssets), 10, true, "repair");
            yield return new ComponentsTableExtensions.Command(AddMissingSelectedMenuPath, context => AddMissingRequiredComponents(context.SelectedAssets),
                context => CanAddMissingRequiredComponents(context.SelectedAssets), 11, true, "repair");
            yield return new ComponentsTableExtensions.Command("Help/Table controls", _ => ShowTableHelp(), null, 0);
            for (var i = 0; i < ComponentsTableThemes.Choices.Length; i++)
            {
                var theme = ComponentsTableThemes.Choices[i];
                yield return new ComponentsTableExtensions.Command(ComponentsTableThemes.MenuPrefix + theme.Label,
                    _ => ComponentsTableThemes.Set(theme.Id), null, 10 + i, false, "theme");
            }
        }

        private void RebuildMenuBar()
        {
            if (_menuBar == null) return;
            _menuTools?.RemoveFromHierarchy();
            _menuBar.Clear();
            var roots = new[] { "File", "Edit", "Selection", "Columns", "View", "Tabs" };
            foreach (var group in BuiltInCommands().Concat(ComponentsTableExtensions.Registered).GroupBy(command => command.Path.Split('/')[0])
                .OrderBy(group => group.Key == "Help" ? int.MaxValue : roots.Contains(group.Key) ? Array.IndexOf(roots, group.Key) : roots.Length)
                .ThenBy(group => group.Key, StringComparer.Ordinal))
            {
                var menu = new ToolbarMenu { text = group.Key, name = "tableMenu:" + group.Key };
                ComponentsTableExtensions.Command previous = null;
                foreach (var command in group.OrderBy(item => item.CellCommand ? 12 : item.Priority)
                    .ThenBy(item => item.CellCommand ? item.Priority : 0).ThenBy(item => item.Path, StringComparer.Ordinal))
                {
                    if (previous != null && previous.Section != command.Section) menu.menu.AppendSeparator();
                    menu.menu.AppendAction(command.Path.Substring(group.Key.Length + 1),
                        _ => ExecuteMenuCommand(command),
                        _ => MenuCommandStatus(command));
                    previous = command;
                }
                _menuBar.Add(menu);
            }
            if (_menuTools != null) _menuBar.Add(_menuTools);
        }

        private DropdownMenuAction.Status MenuCommandStatus(ComponentsTableExtensions.Command command)
        {
            if (IsMathCommand(command) && AssetNameSelection(CommandContext(command, null))) return DropdownMenuAction.Status.Hidden;
            if (!CanExecuteMenuCommand(command)) return DropdownMenuAction.Status.Disabled;
            return command.Path == ComponentsTableThemes.MenuPrefix + ComponentsTableThemes.Current.Label
                || TablePresentationCommandChecked(command.Path)
                || command.Path == "View/Console" && _showConsole
                || command.Path == "View/Saved filters" && _showSavedFilters
                || command.Path == "Tabs/Show tab bar" && _showViewTabs
                || ActiveView != null && command.Path == "Tabs/Switch to/" + ActiveView.Name
                ? DropdownMenuAction.Status.Normal | DropdownMenuAction.Status.Checked
                : DropdownMenuAction.Status.Normal;
        }

        private void RebuildToolbarButtons()
        {
            if (_extensionToolbar == null) return;
            _extensionToolbar.Clear(); _toolbarButtons.Clear();
            foreach (var command in ComponentsTableExtensions.RegisteredToolbarButtons.OrderBy(item => item.Priority).ThenBy(item => item.Path, StringComparer.Ordinal))
            {
                var button = ComponentsEditorUI.Button(command.ToolbarLabel, () => ExecuteMenuCommand(command));
                button.name = "tableToolbarButton:" + command.Path;
                button.tooltip = command.Tooltip ?? command.ToolbarLabel;
                button.AddToClassList("acmp-toolbar-extension-button");
                _extensionToolbar.Add(button); _toolbarButtons.Add(button, command);
            }
            _extensionToolbar.EnableInClassList("acmp-hidden", _toolbarButtons.Count == 0);
            UpdateToolbarButtons();
        }

        private void UpdateToolbarButtons()
        {
            if (_toolbarButtons.Count == 0) return;
            var context = GetContext();
            foreach (var pair in _toolbarButtons) pair.Key.SetEnabled(CanExecuteMenuCommand(pair.Value, context));
        }

        private bool CanExecuteMenuCommand(ComponentsTableExtensions.Command command, ComponentsTableContext context = null)
        {
            try
            {
                context = CommandContext(command, context);
                if (IsMathCommand(command) && AssetNameSelection(context)) return false;
                return (!command.CellCommand || context.SelectedCells.Count > 0)
                    && (command.Validate == null || command.Validate(context));
            }
            catch (Exception exception) { Debug.LogException(exception); return false; }
        }

        private void ExecuteMenuCommand(ComponentsTableExtensions.Command command, ComponentsTableContext context = null)
        {
            context = CommandContext(command, context);
            if (!CanExecuteMenuCommand(command, context)) return;
            try { command.Execute(context); }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                ClipboardMessage("Command failed: " + (command.ToolbarLabel ?? command.Path) + ". " + exception.Message, LogType.Error);
            }
            finally { if (command.RefreshAfterExecute) QueueRefresh(false); }
        }

        private ComponentsTableContext CommandContext(ComponentsTableExtensions.Command command, ComponentsTableContext context)
        {
            context = context ?? GetContext();
            return command.CellCommand && !IsChartCommand(command) && context.SelectedCells.Count == 0 ? AssetNamesContext(context.SelectedAssets) : context;
        }

        private static bool IsChartCommand(ComponentsTableExtensions.Command command) => command.Path.StartsWith("Selection/Charts/", StringComparison.Ordinal);
        private static bool IsMathCommand(ComponentsTableExtensions.Command command) => command.Path.StartsWith("Selection/Math/", StringComparison.Ordinal);
        private static bool AssetNameSelection(ComponentsTableContext context) => context.SelectedCells.Count > 0
            ? context.SelectedCells.All(cell => cell.IsAssetName) : context.SelectedAssets.Count > 0;

        private ComponentsTableContext CellMenuContext(ComponentTableCell cell) =>
            _selectedCells.Any(selected => selected.Key == cell.Key) ? GetContext()
                : new ComponentsTableContext(this, AssetType, _containerPath, _assets, _visible, _selected, new[] { cell });

        private static IEnumerable<ComponentsTableExtensions.Command> BuiltInCellCommands() => SelectionMathCommands().Concat(SelectionOperationCommands()).Concat(SelectionChartCommands());

        private void BuildCellCommandsMenu(DropdownMenu menu, ComponentTableCell cell)
        {
            foreach (var command in BuiltInCellCommands().Concat(ComponentsTableExtensions.RegisteredCellCommands)
                .Where(command => !cell.IsAssetName || !IsMathCommand(command))
                .OrderBy(item => item.Priority).ThenBy(item => item.Path, StringComparer.Ordinal))
                menu.AppendAction(command.Path.Substring("Selection/".Length),
                    _ =>
                    {
                        var context = IsChartCommand(command) ? GetContext() : CellMenuContext(cell);
                        if (!CanExecuteMenuCommand(command, context)) return;
                        if (!IsChartCommand(command)) SelectForMenu(cell);
                        ExecuteMenuCommand(command, context);
                    },
                    _ => CanExecuteMenuCommand(command, IsChartCommand(command) ? GetContext() : CellMenuContext(cell))
                        ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        }
    }
}
