using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    internal static class ComponentTableAssetActions
    {
        internal sealed class Rename
        {
            internal Object Asset;
            internal string Before, Path, After, Destination;
            internal bool Main;
            internal bool Changed => Before != After || (Main && Path != Destination);
        }

        internal sealed class Deletion
        {
            internal Object[] Selected, Affected, SubAssets;
            internal string[] Files, Paths;
        }

        internal static bool CanModify(IEnumerable<Object> assets)
        {
            var targets = assets.Distinct().ToArray();
            return targets.Length > 0 && targets.All(asset => asset is ScriptableObject && AssetDatabase.Contains(asset) && ComponentRequirementsValidator.CanEdit(asset)
                && AssetDatabase.GetAssetPath(asset).StartsWith("Assets/", StringComparison.Ordinal));
        }

        internal static string BuildRenamePlan(Object[] assets, IReadOnlyList<string> names, bool uniqueNames, out List<Rename> plan)
        {
            plan = new List<Rename>();
            if (!CanModify(assets)) return "Some selected assets are no longer available or cannot be renamed.";
            if (assets.Length != names.Count) return "Each selected asset needs a name.";
            var paths = new HashSet<string>(assets.Where(AssetDatabase.IsMainAsset).Select(AssetDatabase.GetAssetPath), StringComparer.OrdinalIgnoreCase);
            var subNames = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < assets.Length; index++)
            {
                var asset = assets[index];
                var name = names[index] ?? "";
                if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name.EndsWith(".", StringComparison.Ordinal)
                    || name.Any(character => char.IsControl(character) || "/\\:*?\"<>|".Contains(character)))
                    return "Enter a name without leading/trailing spaces, a trailing dot, or / \\ : * ? \" < > |.";
                var path = AssetDatabase.GetAssetPath(asset);
                var main = AssetDatabase.IsMainAsset(asset);
                var directory = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
                var extension = System.IO.Path.GetExtension(path);
                string Destination(string value) => directory + "/" + value + extension;
                bool Occupied(string value)
                {
                    if (main)
                    {
                        var destination = Destination(value);
                        if (string.Equals(path, destination, StringComparison.OrdinalIgnoreCase)) return false;
                        return paths.Contains(destination) || !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(destination))
                            || File.Exists(destination) || Directory.Exists(destination);
                    }
                    if (!subNames.TryGetValue(path, out var names))
                        subNames[path] = names = new HashSet<string>(AssetDatabase.LoadAllAssetsAtPath(path).Select(item => item.name), StringComparer.OrdinalIgnoreCase);
                    return !string.Equals(asset.name, value, StringComparison.OrdinalIgnoreCase) && names.Contains(value);
                }
                var requested = name;
                if (!uniqueNames && Occupied(name)) return "An asset with this name already exists here.";
                for (var suffix = 2; Occupied(name); suffix++) name = requested + " (" + suffix + ")";
                if (main) paths.Add(Destination(name));
                else subNames[path].Add(name);
                plan.Add(new Rename { Asset = asset, Before = asset.name, Path = path, After = name, Main = main,
                    Destination = main ? Destination(name) : path });
            }
            return null;
        }

        internal static string ApplyRename(IReadOnlyList<Rename> plan, out int changed)
        {
            changed = 0;
            // Check the entire preview before writing, including files created since it was shown.
            foreach (var item in plan)
            {
                if (!CanModify(new[] { item.Asset }) || item.Asset.name != item.Before || AssetDatabase.GetAssetPath(item.Asset) != item.Path)
                    return "The assets changed. Review the updated preview before applying.";
                if (item.Main && !string.Equals(item.Path, item.Destination, StringComparison.OrdinalIgnoreCase)
                    && (!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(item.Destination)) || File.Exists(item.Destination) || Directory.Exists(item.Destination)))
                    return "The destination now exists: " + item.Destination;
                if (!item.Main && item.Changed && AssetDatabase.LoadAllAssetsAtPath(item.Path).Any(asset => asset != item.Asset
                    && string.Equals(asset.name, item.After, StringComparison.OrdinalIgnoreCase)))
                    return "An asset with this name now exists: " + item.After;
            }
            var errors = new List<string>();
            var applied = new List<Rename>();
            foreach (var item in plan) AssetDatabase.SaveAssetIfDirty(item.Asset);
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var item in plan.Where(item => item.Changed))
                    try
                    {
                        if (item.Main)
                        {
                            var error = AssetDatabase.RenameAsset(item.Path, item.After);
                            if (!string.IsNullOrEmpty(error)) { errors.Add(item.Before + ": " + error); continue; }
                        }
                        applied.Add(item);
                    }
                    catch (Exception exception) { errors.Add(item.Before + ": " + exception.Message); }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            // Saving while imports are paused can recreate the old file. Resolve new paths first.
            foreach (var item in applied.Where(item => item.Main))
                AssetDatabase.ImportAsset(item.Destination, ImportAssetOptions.ForceSynchronousImport);
            foreach (var item in applied)
                try
                {
                    if (!item.Main) Undo.RecordObject(item.Asset, "Rename asset");
                    item.Asset.name = item.After;
                    EditorUtility.SetDirty(item.Asset); AssetDatabase.SaveAssetIfDirty(item.Asset);
                    changed++;
                }
                catch (Exception exception) { errors.Add(item.Before + ": " + exception.Message); }
            return errors.Count == 0 ? null : string.Join("\n", errors);
        }

        internal static string BuildDeletion(Object[] selected, out Deletion plan)
        {
            plan = null;
            if (!CanModify(selected)) return "Some selected assets are no longer available or cannot be deleted.";
            var files = selected.Where(AssetDatabase.IsMainAsset).Select(AssetDatabase.GetAssetPath).Distinct().ToArray();
            var subAssets = selected.Where(asset => !files.Contains(AssetDatabase.GetAssetPath(asset))).Distinct().ToArray();
            var affected = files.SelectMany(AssetDatabase.LoadAllAssetsAtPath).Concat(subAssets).Distinct().ToArray();
            plan = new Deletion { Selected = selected, Files = files, SubAssets = subAssets, Affected = affected,
                Paths = selected.Select(AssetDatabase.GetAssetPath).ToArray() };
            return null;
        }

        internal static string Delete(Deletion plan, out int deleted)
        {
            deleted = 0;
            var problem = BuildDeletion(plan.Selected, out var current);
            if (problem != null) return problem;
            if (!plan.Paths.SequenceEqual(current.Paths) || !new HashSet<Object>(plan.Affected).SetEquals(current.Affected))
                return "The assets changed. Review the updated list before confirming deletion.";
            var errors = new List<string>();
            foreach (var asset in plan.Affected) AssetDatabase.SaveAssetIfDirty(asset);
            if (plan.Files.Length > 0)
            {
                var counts = plan.Files.ToDictionary(path => path, path => AssetDatabase.LoadAllAssetsAtPath(path).Length);
                var failed = new List<string>();
                AssetDatabase.MoveAssetsToTrash(plan.Files, failed);
                deleted += plan.Files.Where(path => !failed.Contains(path)).Sum(path => counts[path]);
                errors.AddRange(failed.Select(path => "Could not delete " + path));
            }
            foreach (var group in plan.SubAssets.GroupBy(AssetDatabase.GetAssetPath))
            {
                var owner = AssetDatabase.LoadMainAssetAtPath(group.Key);
                foreach (var asset in group)
                    try { Undo.DestroyObjectImmediate(asset); deleted++; }
                    catch (Exception exception) { errors.Add(group.Key + ": " + exception.Message); }
                if (owner != null) { EditorUtility.SetDirty(owner); AssetDatabase.SaveAssetIfDirty(owner); }
            }
            return errors.Count == 0 ? null : string.Join("\n", errors);
        }
    }
}
