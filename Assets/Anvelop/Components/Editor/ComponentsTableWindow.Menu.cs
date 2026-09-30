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
        internal static readonly HashSet<string> BuiltInMenuPaths = new HashSet<string>(new[]
        {
            "File/Refresh", "File/Export TSV", "Edit/Undo", "Edit/Redo", "Edit/Copy", "Edit/Paste",
            "Selection/All assets", "Selection/No assets", "Selection/Invert assets", "Selection/Clear cells",
            "Selection/Select in Project", "Selection/Select column", "View/Unpin all columns", "Help/Table controls"
        }.Concat(ComponentsTableThemes.Choices.Select(theme => ComponentsTableThemes.MenuPrefix + theme.Label)));

        /// <summary>Capture this window's current rows and cell selection for an editor extension.</summary>
        public ComponentsTableContext GetContext() => new ComponentsTableContext(this, AssetType, _containerPath,
            _assets, _visible, _selected, _selectedCells);

        internal void RefreshFromExtension(bool rescan) => QueueRefresh(rescan);

        private IEnumerable<ComponentsTableExtensions.Command> BuiltInCommands()
        {
            yield return new ComponentsTableExtensions.Command("File/Refresh", _ => Refresh(true), null, 0);
            yield return new ComponentsTableExtensions.Command("File/Export TSV", _ => ExportRows(), context => context.VisibleAssets.Count > 0, 1);
            yield return new ComponentsTableExtensions.Command("Edit/Undo", _ => Undo.PerformUndo(), null, 0);
            yield return new ComponentsTableExtensions.Command("Edit/Redo", _ => Undo.PerformRedo(), null, 1);
            yield return new ComponentsTableExtensions.Command("Edit/Copy", _ => CopyCells(), context => context.SelectedCells.Count > 0, 2);
            yield return new ComponentsTableExtensions.Command("Edit/Paste", _ => PasteCells(), context => context.SelectedCells.Count > 0, 3);
            yield return new ComponentsTableExtensions.Command("Selection/All assets", _ => SetSelection(_visible), null, 0);
            yield return new ComponentsTableExtensions.Command("Selection/No assets", _ => SetSelection(Array.Empty<Object>()), null, 1);
            yield return new ComponentsTableExtensions.Command("Selection/Invert assets", _ => SetSelection(_visible.Where(asset => !_selected.Contains(asset)).ToArray()), null, 2);
            yield return new ComponentsTableExtensions.Command("Selection/Clear cells", _ => { _selectedCells.Clear(); UpdateCellSelection(); }, context => context.SelectedCells.Count > 0, 3);
            yield return new ComponentsTableExtensions.Command("Selection/Select in Project", _ => Selection.objects = _selected.ToArray(), context => context.SelectedAssets.Count > 0, 4);
            yield return new ComponentsTableExtensions.Command("Selection/Select column", _ => SelectCellColumn(), context => context.SelectedCells.Count > 0, 5);
            yield return new ComponentsTableExtensions.Command("View/Unpin all columns", _ => ClearColumnPins(), _ => _pinAssetNames || _pinnedColumnKeys.Count > 0, 0);
            yield return new ComponentsTableExtensions.Command("Help/Table controls", _ => ShowTableHelp(), null, 0);
            for (var i = 0; i < ComponentsTableThemes.Choices.Length; i++)
            {
                var theme = ComponentsTableThemes.Choices[i];
                yield return new ComponentsTableExtensions.Command(ComponentsTableThemes.MenuPrefix + theme.Label,
                    _ => ComponentsTableThemes.Set(theme.Id), null, 10 + i, false);
            }
        }

        private void RebuildMenuBar()
        {
            if (_menuBar == null) return;
            _menuBar.Clear();
            foreach (var group in BuiltInCommands().Concat(ComponentsTableExtensions.Registered).GroupBy(command => command.Path.Split('/')[0]))
            {
                var menu = new ToolbarMenu { text = group.Key, name = "tableMenu:" + group.Key };
                foreach (var command in group.OrderBy(item => item.Priority).ThenBy(item => item.Path, StringComparer.Ordinal))
                    menu.menu.AppendAction(command.Path.Substring(group.Key.Length + 1),
                        _ => ExecuteMenuCommand(command),
                        _ => MenuCommandStatus(command));
                _menuBar.Add(menu);
            }
        }

        private DropdownMenuAction.Status MenuCommandStatus(ComponentsTableExtensions.Command command)
        {
            if (!CanExecuteMenuCommand(command)) return DropdownMenuAction.Status.Disabled;
            return command.Path == ComponentsTableThemes.MenuPrefix + ComponentsTableThemes.Current.Label
                ? DropdownMenuAction.Status.Normal | DropdownMenuAction.Status.Checked
                : DropdownMenuAction.Status.Normal;
        }

        private bool CanExecuteMenuCommand(ComponentsTableExtensions.Command command)
        {
            try { return command.Validate == null || command.Validate(GetContext()); }
            catch (Exception exception) { Debug.LogException(exception); return false; }
        }

        private void ExecuteMenuCommand(ComponentsTableExtensions.Command command)
        {
            if (!CanExecuteMenuCommand(command)) return;
            try { command.Execute(GetContext()); }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                ClipboardMessage("Command failed: " + command.Path + ". See Console for details.");
            }
            finally { if (command.RefreshAfterExecute) QueueRefresh(false); }
        }
    }
}
