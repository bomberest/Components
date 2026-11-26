using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    internal enum ComponentTableAssetAction { Rename, Delete }

    internal sealed class ComponentTableAssetActionWindow : EditorWindow
    {
        private ComponentsTableWindow owner;
        private Object[] targets;
        private ComponentTableAssetAction action;
        private string pattern;
        private List<ComponentTableAssetActions.Rename> renamePlan;
        private ComponentTableAssetActions.Deletion deletion;
        private ListView preview;
        private Label error, summary;
        private Button apply;
        private IVisualElementScheduledItem pendingPreview;

        internal static ComponentTableAssetActionWindow Open(ComponentsTableWindow owner, Object[] targets, ComponentTableAssetAction action)
        {
            var window = CreateInstance<ComponentTableAssetActionWindow>();
            window.owner = owner; window.targets = targets; window.action = action;
            window.pattern = targets[0].name;
            window.titleContent = new GUIContent(window.Title);
            window.minSize = new Vector2(440, 300);
            var center = owner.position.center;
            const int height = 350;
            window.ShowUtility(); window.position = new Rect(center.x - 280, center.y - height / 2f, 560, height);
            return window;
        }

        private string Title => action == ComponentTableAssetAction.Delete ? "Delete assets" : "Rename asset";
        private void OnEnable() { ComponentsTableThemes.Changed += ThemeChanged; AssemblyReloadEvents.beforeAssemblyReload += Close; }
        private void OnDisable() { pendingPreview?.Pause(); ComponentsTableThemes.Changed -= ThemeChanged; AssemblyReloadEvents.beforeAssemblyReload -= Close; }
        private void ThemeChanged() => ComponentsTableThemes.Apply(rootVisualElement);
        private void OnFocus() { if (apply != null) UpdatePreview(); }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear(); ComponentsTableThemes.Apply(root);
            root.AddToClassList("acmp-table-window"); root.AddToClassList("acmp-operation-window"); root.AddToClassList("acmp-asset-action-window");
            if (targets == null) return;
            root.RegisterCallback<KeyDownEvent>(evt => { if (evt.keyCode == KeyCode.Escape) { Close(); evt.StopPropagation(); } });
            var header = new VisualElement(); header.AddToClassList("acmp-operation-header"); root.Add(header);
            header.Add(ComponentsEditorUI.Text(Title, "acmp-operation-title"));
            var scope = ComponentsEditorUI.Text(targets.Length == 1 ? "1 asset" : $"{targets.Length} assets", "acmp-muted");
            scope.tooltip = "Actions apply to these assets even if the table selection changes."; header.Add(scope);
            var parameters = new VisualElement(); parameters.AddToClassList("acmp-operation-content"); root.Add(parameters);
            if (action != ComponentTableAssetAction.Delete)
            {
                var form = new VisualElement(); form.AddToClassList("acmp-operation-form"); parameters.Add(form);
                var input = new TextField("Name") { name = "assetRenamePattern", value = pattern };
                input.RegisterValueChangedCallback(evt => { pattern = evt.newValue; QueuePreview(); }); form.Add(input);
                parameters.Add(ComponentsEditorUI.Text("Use a name without the file extension.", "acmp-muted"));
            }
            else
            {
                var hint = ComponentsEditorUI.Text("Delete these assets? Files are moved to Trash; deleting a file also removes its sub-assets.\nReferences to deleted assets will become missing.", "acmp-muted");
                hint.AddToClassList("acmp-asset-action-hint"); parameters.Add(hint);
            }
            error = ComponentsEditorUI.Text("", "acmp-operation-error"); error.name = "assetActionError"; parameters.Add(error);
            var columns = new VisualElement(); columns.AddToClassList("acmp-operation-columns"); root.Add(columns);
            var before = ComponentsEditorUI.Text(action == ComponentTableAssetAction.Delete ? "Assets to delete" : "Current name", "acmp-muted");
            before.AddToClassList("acmp-asset-action-column"); columns.Add(before);
            if (action != ComponentTableAssetAction.Delete)
            {
                var after = ComponentsEditorUI.Text("New name", "acmp-muted"); after.AddToClassList("acmp-asset-action-column"); columns.Add(after);
            }
            preview = new ListView { name = "assetActionPreview", fixedItemHeight = 48, selectionType = SelectionType.None,
                makeItem = MakePreview, bindItem = BindPreview };
            preview.AddToClassList("acmp-asset-action-preview"); root.Add(preview);
            var footer = new VisualElement(); footer.AddToClassList("acmp-operation-footer"); root.Add(footer);
            summary = ComponentsEditorUI.Text("", "acmp-muted"); summary.name = "assetActionSummary"; footer.Add(summary);
            var cancel = ComponentsEditorUI.Button("Cancel", Close); cancel.name = "assetActionCancel"; footer.Add(cancel);
            apply = ComponentsEditorUI.Button(action == ComponentTableAssetAction.Delete ? "Delete" : "Rename", Apply, true);
            apply.name = "assetActionApply"; apply.EnableInClassList("acmp-asset-action-delete", action == ComponentTableAssetAction.Delete); footer.Add(apply);
            UpdatePreview();
            if (action == ComponentTableAssetAction.Rename) root.schedule.Execute(() => { root.Q<TextField>("assetRenamePattern").Focus(); root.Q<TextField>("assetRenamePattern").SelectAll(); });
        }

        private VisualElement MakePreview()
        {
            var row = new VisualElement(); row.AddToClassList("acmp-asset-action-row");
            var before = new VisualElement(); before.AddToClassList("acmp-asset-action-column"); row.Add(before);
            before.Add(ComponentsEditorUI.Text("", "acmp-asset-action-name")); before.Add(ComponentsEditorUI.Text("", "acmp-asset-action-path"));
            if (action != ComponentTableAssetAction.Delete)
            {
                var after = ComponentsEditorUI.Text("", "acmp-asset-action-after"); after.AddToClassList("acmp-asset-action-column"); row.Add(after);
            }
            return row;
        }

        private void BindPreview(VisualElement row, int index)
        {
            var asset = action == ComponentTableAssetAction.Delete ? deletion.Affected[index] : renamePlan[index].Asset;
            var name = row.Q<Label>(className: "acmp-asset-action-name");
            name.enableRichText = false;
            name.text = asset != null ? asset.name : "(missing)"; name.tooltip = name.text;
            var path = row.Q<Label>(className: "acmp-asset-action-path");
            path.enableRichText = false;
            path.text = (AssetDatabase.IsSubAsset(asset) ? "Sub-asset · " : "") + AssetDatabase.GetAssetPath(asset); path.tooltip = path.text;
            if (action != ComponentTableAssetAction.Delete)
            {
                var after = row.Q<Label>(className: "acmp-asset-action-after"); after.text = renamePlan[index].After;
                after.enableRichText = false;
                after.tooltip = renamePlan[index].Destination; after.EnableInClassList("acmp-operation-value-changed", renamePlan[index].Changed);
            }
            row.EnableInClassList("acmp-operation-preview-alternate", index % 2 == 1);
        }

        private void QueuePreview()
        {
            apply.SetEnabled(false); pendingPreview?.Pause();
            pendingPreview = rootVisualElement.schedule.Execute(UpdatePreview); pendingPreview.ExecuteLater(100);
        }

        private void UpdatePreview()
        {
            pendingPreview?.Pause();
            var problem = action == ComponentTableAssetAction.Delete ? ComponentTableAssetActions.BuildDeletion(targets, out deletion)
                : ComponentTableAssetActions.BuildRenamePlan(targets, new[] { pattern }, false, out renamePlan);
            SetError(problem);
            var count = problem != null ? 0 : action == ComponentTableAssetAction.Delete ? deletion.Affected.Length : renamePlan.Count(item => item.Changed);
            apply.SetEnabled(owner != null && problem == null && count > 0);
            summary.text = problem != null ? "Check parameters" : action == ComponentTableAssetAction.Delete ? $"{count} objects will be deleted"
                : count == 0 ? "No changes" : $"{count} of {targets.Length} will change";
            summary.tooltip = summary.text;
            preview.itemsSource = problem != null ? Array.Empty<Object>() : action == ComponentTableAssetAction.Delete ? deletion.Affected : targets;
            preview.Rebuild();
        }

        private void SetError(string problem)
        {
            error.text = problem ?? ""; error.EnableInClassList("acmp-hidden", problem == null);
        }

        private void Apply()
        {
            if (owner == null || !apply.enabledSelf) return;
            string problem;
            int changed;
            try
            {
                problem = action == ComponentTableAssetAction.Delete ? ComponentTableAssetActions.Delete(deletion, out changed)
                    : ComponentTableAssetActions.ApplyRename(renamePlan, out changed);
            }
            catch (Exception exception) { owner.Refresh(true); owner.Log(exception.Message, LogType.Error); SetError(exception.Message); apply.SetEnabled(false); return; }
            if (problem != null && changed == 0) { UpdatePreview(); SetError(problem); return; }
            owner.CompleteAssetAction(targets, action != ComponentTableAssetAction.Delete);
            owner.Log((action == ComponentTableAssetAction.Delete ? "Deleted " : "Renamed ") + changed + " assets."
                + (problem != null ? "\n" + problem : ""), problem == null ? LogType.Log : LogType.Error);
            Close();
        }
    }
}
