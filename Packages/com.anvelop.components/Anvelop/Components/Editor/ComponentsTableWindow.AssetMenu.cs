using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        private static readonly Type NativeInspectorType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.InspectorWindow");
        private static readonly MethodInfo LockNativeInspector = NativeInspectorType?.GetMethod("SetObjectsLocked",
            BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(List<Object>) }, null);
        private static readonly MethodInfo SaveNativeInspectorLock = NativeInspectorType?.GetMethod("PrepareLockedObjectsForSerialization",
            BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly PropertyInfo NativeInspectorTracker = NativeInspectorType?.GetProperty("tracker",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private Object _renamingAsset;
        private Label _assetRenameHost;
        private TextField _assetRenameInput;
        private string _assetRenameBefore, _assetRenamePath;

        internal void BuildAssetMenu(DropdownMenu menu, Object asset)
        {
            menu.AppendAction("Open in New Inspector", _ => OpenAssetInNewInspector(asset),
                _ => asset != null && LockNativeInspector != null && NativeInspectorTracker != null && SaveNativeInspectorLock != null
                    ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            menu.AppendSeparator();
            menu.AppendAction("Duplicate assets", _ => DuplicateAssets(AssetMenuTargets(asset)),
                _ => CanDuplicateAssets(AssetMenuTargets(asset)) ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            menu.AppendAction("Rename…", _ => OpenAssetAction(AssetMenuTargets(asset), ComponentTableAssetAction.Rename),
                _ => AssetMenuTargets(asset).Length == 1 && ComponentTableAssetActions.CanModify(AssetMenuTargets(asset))
                    ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            menu.AppendSeparator();
            foreach (var command in SelectionOperationCommands().Where(command => command.Path.StartsWith("Selection/Text/", StringComparison.Ordinal))
                .Concat(ComponentsTableExtensions.RegisteredCellCommands).Where(command => !IsMathCommand(command)).OrderBy(command => command.Priority))
                menu.AppendAction(command.Path.Substring("Selection/".Length),
                    _ => ExecuteMenuCommand(command, AssetNamesContext(AssetMenuTargets(asset))),
                    _ => CanExecuteMenuCommand(command, AssetNamesContext(AssetMenuTargets(asset)))
                        ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            menu.AppendSeparator();
            menu.AppendAction("Delete assets…", _ => OpenAssetAction(AssetMenuTargets(asset), ComponentTableAssetAction.Delete),
                _ => ComponentTableAssetActions.CanModify(AssetMenuTargets(asset)) ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        }

        private Object[] AssetMenuTargets(Object asset) => asset == null ? Array.Empty<Object>()
            : _selected.Contains(asset) ? _selected.ToArray() : new[] { asset };

        private ComponentsTableContext AssetNamesContext(IEnumerable<Object> assets)
        {
            var targets = assets.Distinct().OrderBy(asset => _visible.IndexOf(asset)).ToArray();
            return new ComponentsTableContext(this, AssetType, _containerPath, _assets, _visible, targets,
                targets.Select(ComponentTableCell.AssetName));
        }

        private void OpenAssetAction(IEnumerable<Object> assets, ComponentTableAssetAction action)
        {
            var targets = assets.Distinct().OrderBy(asset => _visible.IndexOf(asset)).ToArray();
            if (!ComponentTableAssetActions.CanModify(targets) || (action == ComponentTableAssetAction.Rename && targets.Length != 1)) return;
            FinishViewEditing(false);
            ComponentTableAssetActionWindow.Open(this, targets, action);
        }

        internal void CompleteAssetAction(Object[] targets, bool renamed)
        {
            Refresh(true);
            if (renamed) SetSelection(targets);
        }

        private void BeginAssetNameEdit(Object asset, Label label = null)
        {
            if (!ComponentTableAssetActions.CanModify(new[] { asset }) || !_visible.Contains(asset)
                || _table.columns.FirstOrDefault(column => column.name == "asset")?.visible != true) return;
            if (_renamingAsset == asset && _assetRenameInput != null) { FocusAssetNameEditor(_assetRenameInput); return; }
            EndAssetNameEdit(true, false);
            foreach (var cell in _cells.Where(cell => cell.Editing).ToArray()) cell.EndEdit();
            CancelRowDrag();
            SetSelection(new[] { asset });
            label = label ?? _pinnedRows.Keys.FirstOrDefault(item => item.panel != null && item.userData as Object == asset);
            if (label == null)
            {
                _table.ScrollToItem(_visible.IndexOf(asset));
                rootVisualElement.schedule.Execute(() => BeginAssetNameEdit(asset));
                return;
            }
            var host = _pinAssetNames && _pinnedRows.TryGetValue(label, out var pinned) && !pinned.ClassListContains("acmp-hidden") ? pinned : label;
            _renamingAsset = asset; _assetRenameHost = host;
            _assetRenameBefore = asset.name; _assetRenamePath = AssetDatabase.GetAssetPath(asset);
            var input = _assetRenameInput = new TextField { name = "assetNameEditor", value = asset.name,
                tooltip = "Enter to rename · Escape to cancel. File extension stays unchanged." };
            input.AddToClassList("acmp-asset-name-editor"); input.style.fontSize = 12 * TableScale;
            host.Add(input);
            var focused = false;
            input.RegisterCallback<FocusInEvent>(_ => focused = true);
            input.RegisterValueChangedCallback(_ => input.RemoveFromClassList("acmp-asset-name-error"));
            input.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            input.RegisterCallback<PointerUpEvent>(evt => evt.StopPropagation());
            input.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter && evt.keyCode != KeyCode.Escape) return;
                EndAssetNameEdit(evt.keyCode != KeyCode.Escape);
                evt.StopPropagation(); evt.PreventDefault();
            });
            input.RegisterCallback<FocusOutEvent>(evt =>
            {
                if (evt.relatedTarget is VisualElement next && (next == input || input.Contains(next))) return;
                input.schedule.Execute(() => { if (_assetRenameInput == input) EndAssetNameEdit(true, false); });
            });
            input.schedule.Execute(() =>
            {
                if (_assetRenameInput != input || !(input.worldBound.width > 0)) return;
                FocusAssetNameEditor(input); input.SelectAll();
            }).Every(1).Until(() => focused || _assetRenameInput != input);
        }

        private static void FocusAssetNameEditor(TextField input) => input.Q("unity-text-input")?.Q<TextElement>()?.Focus();

        private void EndAssetNameEdit(bool apply, bool focusTable = true)
        {
            var input = _assetRenameInput;
            if (input == null) return;
            var asset = _renamingAsset;
            List<ComponentTableAssetActions.Rename> plan = null;
            var problem = apply && input.value != _assetRenameBefore
                ? asset == null || asset.name != _assetRenameBefore || AssetDatabase.GetAssetPath(asset) != _assetRenamePath
                    ? "The asset changed. Start renaming again."
                    : ComponentTableAssetActions.BuildRenamePlan(new[] { asset }, new[] { input.value }, false, out plan)
                : null;
            if (problem != null && focusTable)
            {
                input.AddToClassList("acmp-asset-name-error"); input.tooltip = problem;
                FocusAssetNameEditor(input); return;
            }
            _assetRenameInput = null; _assetRenameHost = null; _renamingAsset = null;
            input.RemoveFromHierarchy();
            if (problem != null) Log(problem, LogType.Warning);
            else if (plan != null)
            {
                try
                {
                    problem = ComponentTableAssetActions.ApplyRename(plan, out _);
                    Refresh(true);
                    Log(problem ?? $"Renamed asset to {asset.name}.", problem == null ? LogType.Log : LogType.Error);
                }
                catch (Exception exception) { Refresh(true); Log(exception.Message, LogType.Error); }
            }
            if (focusTable) _table?.Focus();
        }

        private void CancelAssetNameEdit(Label label)
        {
            if (_assetRenameHost == label || _pinnedRows.TryGetValue(label, out var pinned) && _assetRenameHost == pinned)
                EndAssetNameEdit(false, false);
        }

        private static bool CanDuplicateAssets(IEnumerable<Object> assets)
        {
            var targets = assets.Distinct().ToArray();
            return targets.Length > 0 && targets.All(asset => asset is ScriptableObject
                && AssetDatabase.GetAssetPath(asset).StartsWith("Assets/", StringComparison.Ordinal));
        }

        private void DuplicateAssets(IEnumerable<Object> assets)
        {
            var targets = assets.Distinct().ToArray();
            if (!CanDuplicateAssets(targets)) return;
            FinishViewEditing(false);
            // CopyAsset reads files; save pending edits on the selected assets first.
            foreach (var asset in targets) AssetDatabase.SaveAssetIfDirty(asset);
            var paths = new List<string>();
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var asset in targets)
                    try
                    {
                        var path = AssetDatabase.GetAssetPath(asset);
                        var mainAsset = AssetDatabase.IsMainAsset(asset);
                        if (!mainAsset)
                        {
                            var invalid = Path.GetInvalidFileNameChars();
                            var name = new string(asset.name.Select(character => invalid.Contains(character) || character == '\\' ? '_' : character).ToArray());
                            if (string.IsNullOrWhiteSpace(name)) name = asset.GetType().Name;
                            path = Path.GetDirectoryName(path).Replace('\\', '/') + "/" + name + ".asset";
                        }
                        var destination = AssetDatabase.GenerateUniqueAssetPath(path);
                        if (mainAsset)
                        {
                            if (!AssetDatabase.CopyAsset(path, destination)) throw new InvalidOperationException("Unity could not copy the asset.");
                        }
                        else
                        {
                            // A selected sub-asset gets its own file, without copying its whole owner.
                            var copy = Instantiate(asset);
                            try
                            {
                                copy.name = Path.GetFileNameWithoutExtension(destination); copy.hideFlags = HideFlags.None;
                                AssetDatabase.CreateAsset(copy, destination);
                            }
                            finally { if (!AssetDatabase.Contains(copy)) DestroyImmediate(copy); }
                        }
                        paths.Add(destination);
                    }
                    catch (Exception exception) { Log($"Could not duplicate {asset.name}: {exception.Message}", LogType.Error); }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            foreach (var path in paths) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var copies = paths.Select(AssetDatabase.LoadMainAssetAtPath).Where(copy => copy != null).ToArray();
            foreach (var copy in copies)
            {
                copy.name = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(copy));
                EditorUtility.SetDirty(copy); AssetDatabase.SaveAssetIfDirty(copy);
            }
            if (copies.Length > 0)
            {
                Refresh(true); SetSelection(copies);
                if (_selected.Count > 0) _table.ScrollToItem(_visible.IndexOf(_selected[0]));
            }
            Log($"Duplicated {copies.Length} of {targets.Length} assets."
                + (copies.Length > 0 ? "\n" + string.Join("\n", copies.Select(AssetDatabase.GetAssetPath)) : ""));
        }

        private EditorWindow OpenAssetInNewInspector(Object asset)
        {
            if (asset == null) return null;
            var targets = _selected.Where(selected => selected != null).Distinct().ToList();
            if (targets.Count <= 1) targets = new List<Object> { asset };
            var inspector = (EditorWindow)ScriptableObject.CreateInstance(NativeInspectorType);
            try
            {
                inspector.Show();
                LockNativeInspector.Invoke(inspector, new object[] { targets });
                ((ActiveEditorTracker)NativeInspectorTracker.GetValue(inspector)).ForceRebuild();
                SaveNativeInspectorLock.Invoke(inspector, null);
                inspector.Repaint(); inspector.Focus();
                return inspector;
            }
            catch
            {
                inspector.Close();
                throw;
            }
        }
    }
}
