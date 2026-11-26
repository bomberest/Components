using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anvelop.Components.Editor
{
#if UNITY_6000_6_OR_NEWER
    // Preserve the Editor Undo snapshot and subscriptions of open filter panels across Play mode.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static class ComponentTableSavedFilters
    {
        [Serializable]
        internal sealed class Entry
        {
            public string Id;
            public string Name;
            public string Query;
            public string Group;
        }

        [Serializable]
        private sealed class Data
        {
            public List<Entry> Filters = new List<Entry>();
            public List<string> Groups = new List<string>();
        }

        // EditorPrefs is not an Undo target. Keep a session-only snapshot and persist it after Undo/Redo.
        private sealed class UndoState : ScriptableObject
        {
            public string Json;
            public bool Exists;
        }

        private static UndoState _undoState;
        private static string _appliedJson;
        private static bool _appliedExists;

        static ComponentTableSavedFilters()
        {
            Undo.undoRedoPerformed += UndoRedo;
            AssemblyReloadEvents.beforeAssemblyReload += () =>
            {
                if (_undoState != null) UnityEngine.Object.DestroyImmediate(_undoState);
            };
        }

        internal static string PreferenceKey => "Anvelop.Components.Table.SavedFilters." + Application.dataPath;
        internal static event Action Changed;

        private static Data Read()
        {
            try
            {
                var data = JsonUtility.FromJson<Data>(EditorPrefs.GetString(PreferenceKey, ""));
                if (data != null)
                {
                    if (data.Filters == null) data.Filters = new List<Entry>();
                    data.Filters.RemoveAll(entry => entry == null || string.IsNullOrEmpty(entry.Id)
                        || string.IsNullOrWhiteSpace(entry.Name) || string.IsNullOrWhiteSpace(entry.Query));
                    // Migrate older data that only stored a group on each entry. Keep empty named groups.
                    data.Groups = (data.Groups ?? new List<string>()).Concat(data.Filters.Select(entry => entry.Group))
                        .Select(NormalizeGroup).Where(group => group.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    foreach (var entry in data.Filters) entry.Group = CanonicalGroup(data, entry.Group);
                    return data;
                }
            }
            catch (ArgumentException) { }
            return new Data();
        }

        private static string NormalizeGroup(string group) => string.Equals(group?.Trim(), "Ungrouped", StringComparison.OrdinalIgnoreCase) ? "" : group?.Trim() ?? "";

        internal static List<Entry> All() => Read().Filters
            .OrderBy(entry => entry.Group, Comparer<string>.Create(ComponentsTableWindow.CompareNaturalText))
            .ThenBy(entry => entry.Name, Comparer<string>.Create(ComponentsTableWindow.CompareNaturalText)).ThenBy(entry => entry.Id, StringComparer.Ordinal).ToList();

        private static string CanonicalGroup(Data data, string group)
        {
            group = NormalizeGroup(group);
            return data.Groups.FirstOrDefault(item => string.Equals(item, group, StringComparison.OrdinalIgnoreCase)) ?? group;
        }

        internal static List<string> Groups() => Read().Groups
            .OrderBy(group => group, Comparer<string>.Create(ComponentsTableWindow.CompareNaturalText)).ToList();

        internal static string UniqueName(string name, IEnumerable<string> existing)
        {
            var names = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
            if (!names.Contains(name)) return name;
            var start = name.LastIndexOf(" (", StringComparison.Ordinal);
            if (start >= 0 && name.EndsWith(")", StringComparison.Ordinal)
                && int.TryParse(name.Substring(start + 2, name.Length - start - 3), out var suffix) && suffix >= 2)
                name = name.Substring(0, start);
            for (var index = 2; ; index++)
            {
                var candidate = name + " (" + index + ")";
                if (!names.Contains(candidate)) return candidate;
            }
        }

        internal static string Save(string id, string name, string query, string group)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Enter a name for the filter.";
            if (string.IsNullOrWhiteSpace(query)) return "Enter a filter in the search field first.";
            name = name.Trim();
            group = NormalizeGroup(group);
            var data = Read();
            group = CanonicalGroup(data, group);
            var entry = string.IsNullOrEmpty(id) ? null : data.Filters.FirstOrDefault(item => item.Id == id);
            if (!string.IsNullOrEmpty(id) && entry == null) return "This saved filter no longer exists.";
            name = UniqueName(name, data.Filters.Where(item => item.Id != id
                && string.Equals(item.Group, group, StringComparison.OrdinalIgnoreCase)).Select(item => item.Name));
            var action = entry == null ? "Add filter" : entry.Group != group ? "Move saved filter"
                : entry.Name != name ? "Rename saved filter" : "Update saved filter";
            if (entry == null)
            {
                entry = new Entry { Id = Guid.NewGuid().ToString("N") };
                data.Filters.Add(entry);
            }
            entry.Name = name; entry.Query = query; entry.Group = group;
            if (group.Length > 0 && !data.Groups.Contains(group, StringComparer.OrdinalIgnoreCase)) data.Groups.Add(group);
            Write(data, action); return null;
        }

        internal static string Move(string id, string group)
        {
            var entry = Read().Filters.FirstOrDefault(item => item.Id == id);
            return entry == null ? "This saved filter no longer exists." : Save(id, entry.Name, entry.Query, group);
        }

        internal static string RenameGroup(string previous, string name)
        {
            name = NormalizeGroup(name); previous = NormalizeGroup(previous);
            if (previous.Length == 0) return "Ungrouped cannot be renamed.";
            if (name.Length == 0) return "Enter a group name.";
            var data = Read();
            var entries = data.Filters.Where(entry => string.Equals(entry.Group, previous, StringComparison.OrdinalIgnoreCase)).ToList();
            var index = data.Groups.FindIndex(group => string.Equals(group, previous, StringComparison.OrdinalIgnoreCase));
            if (index < 0) return "This group no longer exists.";
            name = UniqueName(name, data.Groups.Where(group => !string.Equals(group, previous, StringComparison.OrdinalIgnoreCase)));
            data.Groups[index] = name;
            foreach (var entry in entries) entry.Group = name;
            Write(data, "Rename filter group"); return null;
        }

        internal static string AddGroup(string name)
        {
            name = NormalizeGroup(name);
            if (name.Length == 0) return "Enter a group name other than Ungrouped.";
            var data = Read();
            data.Groups.Add(UniqueName(name, data.Groups));
            Write(data, "Add filter group"); return null;
        }

        internal static void RemoveGroup(string group)
        {
            group = NormalizeGroup(group);
            if (group.Length == 0) return;
            var data = Read();
            if (data.Groups.RemoveAll(item => string.Equals(item, group, StringComparison.OrdinalIgnoreCase)) == 0) return;
            data.Filters.RemoveAll(entry => string.Equals(entry.Group, group, StringComparison.OrdinalIgnoreCase));
            Write(data, "Delete filter group");
        }

        internal static string Duplicate(string id)
        {
            var data = Read(); var entry = data.Filters.FirstOrDefault(item => item.Id == id);
            if (entry == null) return "This saved filter no longer exists.";
            data.Filters.Add(new Entry { Id = Guid.NewGuid().ToString("N"), Query = entry.Query, Group = entry.Group,
                Name = UniqueName(entry.Name, data.Filters.Where(item => item.Group == entry.Group).Select(item => item.Name)) });
            Write(data, "Duplicate saved filter"); return null;
        }

        internal static string DuplicateGroup(string group)
        {
            var data = Read(); group = CanonicalGroup(data, group);
            if (group.Length > 0 && !data.Groups.Contains(group)) return "This group no longer exists.";
            var name = UniqueName(group.Length == 0 ? "Ungrouped" : group, data.Groups.Concat(new[] { "Ungrouped" }));
            var copies = data.Filters.Where(entry => entry.Group == group).Select(entry => new Entry
                { Id = Guid.NewGuid().ToString("N"), Name = entry.Name, Query = entry.Query, Group = name }).ToList();
            data.Groups.Add(name); data.Filters.AddRange(copies);
            Write(data, "Duplicate filter group"); return null;
        }

        internal static void Remove(string id)
        {
            var data = Read();
            if (data.Filters.RemoveAll(entry => entry.Id == id) > 0) Write(data, "Delete saved filter");
        }

        private static void SyncUndoState()
        {
            if (_undoState == null)
            {
                _undoState = ScriptableObject.CreateInstance<UndoState>();
                _undoState.hideFlags = HideFlags.HideAndDontSave;
                _undoState.name = "Saved table filters";
            }
            // Settings may have been restored or changed externally. Do not replay their old history.
            var json = EditorPrefs.GetString(PreferenceKey, ""); var exists = EditorPrefs.HasKey(PreferenceKey);
            if (_undoState.Json == json && _undoState.Exists == exists) return;
            Undo.ClearUndo(_undoState);
            _undoState.Json = _appliedJson = json; _undoState.Exists = _appliedExists = exists;
        }

        private static void Write(Data data, string action)
        {
            var json = JsonUtility.ToJson(data);
            SyncUndoState();
            if (_undoState.Exists && _undoState.Json == json) return;
            Undo.IncrementCurrentGroup();
            Undo.RegisterCompleteObjectUndo(_undoState, action);
            _undoState.Json = json; _undoState.Exists = true;
            PersistUndoState();
            Undo.IncrementCurrentGroup();
        }

        private static void UndoRedo()
        {
            if (_undoState == null || (_undoState.Json == _appliedJson && _undoState.Exists == _appliedExists)) return;
            if (EditorPrefs.GetString(PreferenceKey, "") != _appliedJson || EditorPrefs.HasKey(PreferenceKey) != _appliedExists)
            { SyncUndoState(); return; }
            PersistUndoState();
        }

        private static void PersistUndoState()
        {
            _appliedJson = _undoState.Json; _appliedExists = _undoState.Exists;
            if (_appliedExists) EditorPrefs.SetString(PreferenceKey, _appliedJson); else EditorPrefs.DeleteKey(PreferenceKey);
            Changed?.Invoke();
        }
    }
}
