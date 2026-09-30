using System;
using System.Collections.Generic;
using System.Linq;

namespace Anvelop.Components.Editor
{
    /// <summary>Editor-only commands shared by all Components Table windows. Use on the main thread.</summary>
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

            internal Command(string path, Action<ComponentsTableContext> execute,
                Predicate<ComponentsTableContext> validate, int priority = 100, bool refreshAfterExecute = true, string section = null)
            { Path = path; Execute = execute; Validate = validate; Priority = priority; RefreshAfterExecute = refreshAfterExecute; Section = section; }

            public void Dispose()
            {
                if (!Commands.TryGetValue(Path, out var current) || current != this) return;
                Commands.Remove(Path);
                Changed?.Invoke();
            }
        }

        private static readonly Dictionary<string, Command> Commands = new Dictionary<string, Command>(StringComparer.Ordinal);
        internal static event Action Changed;
        internal static IEnumerable<Command> Registered => Commands.Values.ToArray();

        /// <summary>
        /// Register a path such as Selection/LogSum or Tools/Reports/Export.
        /// Register from InitializeOnLoadMethod to restore it after a domain reload.
        /// Dispose the returned handle to remove it. Duplicate and built-in paths are rejected.
        /// Callbacks receive a fresh context for the window that opened the menu.
        /// </summary>
        public static IDisposable Register(string path, Action<ComponentsTableContext> execute,
            Predicate<ComponentsTableContext> validate = null, int priority = 100)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Split('/').Length < 2 ||
                path.Split('/').Any(part => string.IsNullOrWhiteSpace(part) || part != part.Trim()))
                throw new ArgumentException("Use a menu path with non-empty segments, for example Selection/LogSum.", nameof(path));
            if (execute == null) throw new ArgumentNullException(nameof(execute));
            if (Commands.Keys.Concat(ComponentsTableWindow.BuiltInMenuPaths).Any(existing =>
                existing == path || existing.StartsWith(path + "/", StringComparison.Ordinal) || path.StartsWith(existing + "/", StringComparison.Ordinal)))
                throw new ArgumentException("A table command already uses this path or conflicts with its submenu: " + path, nameof(path));
            var command = new Command(path, execute, validate, priority);
            Commands.Add(path, command);
            Changed?.Invoke();
            return command;
        }
    }
}
