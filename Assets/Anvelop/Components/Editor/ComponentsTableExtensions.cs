using System;
using System.Collections.Generic;
using System.Linq;

namespace Anvelop.Components.Editor
{
    /// <summary>Editor-only commands shared by all Components Table windows. Use on the main thread.</summary>
#if UNITY_6000_6_OR_NEWER
    // InitializeOnLoad registrations and live window subscriptions belong to the Editor session.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class ComponentsTableExtensions
    {
        internal sealed class Command : IDisposable
        {
            internal readonly string Path;
            internal readonly Action<ComponentsTableContext> Execute;
            internal readonly Predicate<ComponentsTableContext> Validate;
            internal readonly int Priority;
            internal readonly bool RefreshAfterExecute;
            internal readonly string Section;
            internal readonly string ToolbarLabel;
            internal readonly string Tooltip;
            internal readonly bool CellCommand;

            internal Command(string path, Action<ComponentsTableContext> execute,
                Predicate<ComponentsTableContext> validate, int priority = 100, bool refreshAfterExecute = true, string section = null,
                string toolbarLabel = null, string tooltip = null, bool cellCommand = false)
            { Path = path; Execute = execute; Validate = validate; Priority = priority; RefreshAfterExecute = refreshAfterExecute; Section = section;
                ToolbarLabel = toolbarLabel; Tooltip = tooltip; CellCommand = cellCommand; }

            public void Dispose()
            {
                var registry = ToolbarLabel == null ? Commands : ToolbarButtons;
                if (!registry.TryGetValue(Path, out var current) || current != this) return;
                registry.Remove(Path);
                if (ToolbarLabel == null) Changed?.Invoke();
                else ToolbarChanged?.Invoke();
            }
        }

        private static readonly Dictionary<string, Command> Commands = new Dictionary<string, Command>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Command> ToolbarButtons = new Dictionary<string, Command>(StringComparer.Ordinal);
        internal static event Action Changed;
        internal static event Action ToolbarChanged;
        internal static IEnumerable<Command> Registered => Commands.Values.ToArray();
        internal static IEnumerable<Command> RegisteredCellCommands => Commands.Values.Where(command => command.CellCommand).ToArray();
        internal static IEnumerable<Command> RegisteredToolbarButtons => ToolbarButtons.Values.ToArray();

        /// <summary>
        /// Register a path such as Selection/LogSum or Tools/Reports/Export.
        /// Register from InitializeOnLoadMethod to restore it after a domain reload.
        /// Dispose the returned handle to remove it. Duplicate and built-in paths are rejected.
        /// Callbacks receive a fresh context for the window that opened the menu.
        /// </summary>
        public static IDisposable Register(string path, Action<ComponentsTableContext> execute,
            Predicate<ComponentsTableContext> validate = null, int priority = 100)
            => RegisterCommand(path, execute, validate, priority, true, false);

        /// <summary>
        /// Add a cell operation to both Selection and the cell context menu. The path is
        /// relative to Selection, for example Math/Range or My tools/Normalize.
        /// Commands are disabled without selected cells. A context menu uses the full
        /// cell selection when clicked inside it, otherwise only the clicked cell.
        /// Validation and execution receive that same effective selection.
        /// Set refreshAfterExecute to false for reports that only read values.
        /// Register from InitializeOnLoadMethod; dispose the handle to remove the command.
        /// </summary>
        public static IDisposable RegisterCellCommand(string path, Action<ComponentsTableContext> execute,
            Predicate<ComponentsTableContext> validate = null, int priority = 100, bool refreshAfterExecute = true)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Use a cell menu path relative to Selection, for example Math/Range.", nameof(path));
            return RegisterCommand("Selection/" + path, execute, validate, priority, refreshAfterExecute, true);
        }

        private static IDisposable RegisterCommand(string path, Action<ComponentsTableContext> execute,
            Predicate<ComponentsTableContext> validate, int priority, bool refreshAfterExecute, bool cellCommand)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Split('/').Length < 2 ||
                path.Split('/').Any(part => string.IsNullOrWhiteSpace(part) || part != part.Trim()))
                throw new ArgumentException("Use a menu path with non-empty segments, for example Selection/LogSum.", nameof(path));
            if (execute == null) throw new ArgumentNullException(nameof(execute));
            if (Commands.Keys.Concat(ComponentsTableWindow.BuiltInMenuPaths).Any(existing =>
                existing == path || existing.StartsWith(path + "/", StringComparison.Ordinal) || path.StartsWith(existing + "/", StringComparison.Ordinal)))
                throw new ArgumentException("A table command already uses this path or conflicts with its submenu: " + path, nameof(path));
            if (cellCommand && ComponentsTableWindow.BuiltInCellMenuPaths.Any(existing =>
                existing == path || existing.StartsWith(path + "/", StringComparison.Ordinal) || path.StartsWith(existing + "/", StringComparison.Ordinal)))
                throw new ArgumentException("A built-in cell command already uses this path or conflicts with its submenu: " + path, nameof(path));
            var command = new Command(path, execute, validate, priority, refreshAfterExecute,
                section: cellCommand ? "cellCommands" : null, cellCommand: cellCommand);
            Commands.Add(path, command);
            Changed?.Invoke();
            return command;
        }

        /// <summary>
        /// Add a toolbar button to every Components Table window. IDs must be unique among
        /// toolbar buttons. Register from InitializeOnLoadMethod after a domain reload.
        /// Validation and execution receive the current window's selection. Dispose to remove.
        /// </summary>
        public static IDisposable RegisterToolbarButton(string id, string label, Action<ComponentsTableContext> execute,
            Predicate<ComponentsTableContext> validate = null, int priority = 100, string tooltip = null)
        {
            if (string.IsNullOrWhiteSpace(id) || id != id.Trim()) throw new ArgumentException("Use a non-empty unique button ID.", nameof(id));
            if (string.IsNullOrWhiteSpace(label) || label != label.Trim()) throw new ArgumentException("Use a non-empty button label.", nameof(label));
            if (execute == null) throw new ArgumentNullException(nameof(execute));
            if (ToolbarButtons.ContainsKey(id)) throw new ArgumentException("A toolbar button already uses this ID: " + id, nameof(id));
            var command = new Command(id, execute, validate, priority, toolbarLabel: label, tooltip: tooltip);
            ToolbarButtons.Add(id, command);
            ToolbarChanged?.Invoke();
            return command;
        }
    }
}
