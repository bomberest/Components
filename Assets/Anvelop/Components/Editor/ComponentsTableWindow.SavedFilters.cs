using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        internal sealed class SavedFilterNode
        {
            internal int Id;
            internal string Group;
            internal int Count;
            internal ComponentTableSavedFilters.Entry Entry;
        }

        [SerializeField] private bool _showSavedFilters;
        [SerializeField] private List<string> _collapsedSavedFilterGroups = new List<string>();
        private TwoPaneSplitView _savedFiltersSplit;
        private VisualElement _savedFiltersPane;
        private Button _savedFiltersToggle;
        private Button _saveCurrentFilter;
        private Button _allAssetsFilter;
        private TreeView _savedFiltersList;
        private SavedFiltersInteraction _savedFiltersInteraction;
        private Label _savedFiltersEmpty;
        private VisualElement _savedFilterEditor;
        private ScrollView _savedFilterEditorContent;
        private Label _savedFilterDraft;
        private Label _savedFilterError;
        private Label _savedFilterEditorTitle;
        private TextField _savedFilterName;
        private TextField _savedFilterGroup;
        private VisualElement _savedFilterGroupRow;
        private ToolbarMenu _savedFilterGroupMenu;
        private string _savedFilterEditingId;
        private string _savedFilterRenamingGroup;
        private bool _addingSavedFilterGroup;
        private bool _changingSavedFilters;
        private string _savedFiltersSnapshot;
        private readonly Dictionary<int, string> _savedFilterGroups = new Dictionary<int, string>();

        internal static string SavedFiltersVisibilityPreferenceKey => ComponentTableSavedFilters.PreferenceKey + ".Visible";
        private bool CanSaveCurrentFilter => !string.IsNullOrWhiteSpace(_query);
        private bool SavedFilterEditorOpen => _savedFilterEditor != null && !_savedFilterEditor.ClassListContains("acmp-hidden");
        private static string SavedFilterGroupLabel(string group) => string.IsNullOrEmpty(group) ? "Ungrouped" : group;

        private void ConfigureSavedFilters(VisualElement workspace, TwoPaneSplitView table)
        {
            _savedFiltersToggle = ComponentsEditorUI.Button("", () => SetSavedFiltersVisible(!_showSavedFilters));
            _savedFiltersToggle.name = "showSavedFilters";
            _savedFiltersToggle.AddToClassList("acmp-inspector-rail");
            _savedFiltersToggle.AddToClassList("acmp-filters-rail");
            var railLabel = new Label("Filters") { pickingMode = PickingMode.Ignore };
            railLabel.AddToClassList("acmp-inspector-rail-label"); _savedFiltersToggle.Add(railLabel);
            workspace.Add(_savedFiltersToggle);
            _savedFiltersSplit = new TwoPaneSplitView(0, 220, TwoPaneSplitViewOrientation.Horizontal)
            { name = "savedFiltersSplit", viewDataKey = "savedFiltersSplit" };
            _savedFiltersSplit.AddToClassList("acmp-table-body");
            _savedFiltersPane = new VisualElement { name = "savedFiltersPane" };
            _savedFiltersPane.AddToClassList("acmp-saved-filters-pane");
            _savedFiltersSplit.Add(_savedFiltersPane); _savedFiltersSplit.Add(table); workspace.Add(_savedFiltersSplit);

            var header = new VisualElement(); header.AddToClassList("acmp-saved-filters-header"); _savedFiltersPane.Add(header);
            var title = ComponentsEditorUI.Text("Filters", "acmp-saved-filters-title");
            title.tooltip = "Saved filters for all asset types and Components fields in this project."; header.Add(title);
            _saveCurrentFilter = ComponentsEditorUI.Button("Add", () => EditSavedFilter());
            _saveCurrentFilter.name = "saveCurrentFilter"; _saveCurrentFilter.tooltip = "Add the current search to saved filters.";
            header.Add(_saveCurrentFilter);
            var addGroup = ComponentsEditorUI.Button("Add Group", AddSavedFilterGroup);
            addGroup.name = "addSavedFilterGroup"; addGroup.tooltip = "Create an empty filter group."; header.Add(addGroup);
            _savedFilterEditor = new VisualElement { name = "savedFilterEditor" };
            _savedFilterEditorContent = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            _savedFilterEditorContent.AddToClassList("acmp-saved-filter-editor-content");
            _savedFilterEditor.Add(_savedFilterEditorContent);
            _savedFilterEditor.AddToClassList("acmp-saved-filter-editor"); _savedFilterEditor.AddToClassList("acmp-hidden");
            _savedFilterEditorContent.contentContainer.AddToClassList("acmp-saved-filter-form");
            _savedFilterEditorTitle = ComponentsEditorUI.Text("", "acmp-section-title"); _savedFilterEditorContent.Add(_savedFilterEditorTitle);
            _savedFilterName = new TextField("Name") { name = "savedFilterName" }; _savedFilterEditorContent.Add(_savedFilterName);
            _savedFilterGroupRow = new VisualElement(); _savedFilterGroupRow.AddToClassList("acmp-saved-filter-group-field");
            _savedFilterGroup = new TextField("Group") { name = "savedFilterGroup", tooltip = "Enter a new group or choose an existing one. Leave empty for Ungrouped." };
            _savedFilterGroupRow.Add(_savedFilterGroup);
            _savedFilterGroupMenu = new ToolbarMenu { name = "savedFilterGroupMenu", tooltip = "Choose an existing group" };
            _savedFilterGroupRow.Add(_savedFilterGroupMenu); _savedFilterEditorContent.Add(_savedFilterGroupRow);
            foreach (var field in new[] { _savedFilterName, _savedFilterGroup }) field.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
                CommitSavedFilter(); evt.StopPropagation(); evt.PreventDefault();
            });
            _savedFilterDraft = ComponentsEditorUI.Text("", "acmp-muted"); _savedFilterDraft.enableRichText = false;
            _savedFilterDraft.AddToClassList("acmp-saved-filter-draft"); _savedFilterEditorContent.Add(_savedFilterDraft);
            _savedFilterError = ComponentsEditorUI.Text("", "acmp-saved-filter-error"); _savedFilterError.name = "savedFilterError";
            _savedFilterError.AddToClassList("acmp-hidden"); _savedFilterEditorContent.Add(_savedFilterError);
            var actions = new VisualElement(); actions.AddToClassList("acmp-saved-filter-actions");
            actions.Add(ComponentsEditorUI.Button("Cancel", CancelSavedFilterEditor));
            var save = ComponentsEditorUI.Button("Add", CommitSavedFilter, true); save.name = "confirmSavedFilter"; actions.Add(save);
            _savedFilterEditor.Add(actions); _savedFiltersPane.Add(_savedFilterEditor);

            _allAssetsFilter = ComponentsEditorUI.Button("All assets", () => ApplySavedFilterQuery(""));
            _allAssetsFilter.name = "allAssetsFilter"; _allAssetsFilter.AddToClassList("acmp-saved-filters-all");
            _allAssetsFilter.tooltip = "Clear the search and show every asset of the current type."; _savedFiltersPane.Add(_allAssetsFilter);
            var output = new VisualElement(); output.AddToClassList("acmp-saved-filters-output"); _savedFiltersPane.Add(output);
            _savedFiltersList = new TreeView { name = "savedFiltersList", selectionType = SelectionType.Single, fixedItemHeight = 32,
                makeItem = MakeSavedFilterRow, bindItem = BindSavedFilterRow };
            _savedFiltersList.AddToClassList("acmp-saved-filters-list"); output.Add(_savedFiltersList);
            _savedFiltersList.selectionChanged += selection =>
            {
                if (_changingSavedFilters) return;
                var node = selection.OfType<SavedFilterNode>().FirstOrDefault();
                if (node?.Entry != null) ApplySavedFilterQuery(node.Entry.Query);
            };
            _savedFiltersEmpty = ComponentsEditorUI.Text("No saved filters yet.\nEnter a filter above, then click Add.", "acmp-muted");
            _savedFiltersEmpty.pickingMode = PickingMode.Ignore;
            _savedFiltersEmpty.name = "savedFiltersEmpty"; _savedFiltersEmpty.AddToClassList("acmp-saved-filters-empty"); output.Add(_savedFiltersEmpty);
            // The old tree has been detached. Its expansion state was captured before CreateGUI cleared the root.
            _savedFilterGroups.Clear();
            _savedFiltersSnapshot = null;
            _savedFiltersInteraction = new SavedFiltersInteraction(this); _savedFiltersPane.AddManipulator(_savedFiltersInteraction);
            SetSavedFiltersVisible(_showSavedFilters);
        }

        private VisualElement MakeSavedFilterRow()
        {
            var row = new VisualElement(); row.AddToClassList("acmp-saved-filter-row");
            var name = ComponentsEditorUI.Text("", "acmp-saved-filter-name"); name.enableRichText = false; row.Add(name);
            var query = ComponentsEditorUI.Text("", "acmp-muted"); query.enableRichText = false; query.AddToClassList("acmp-saved-filter-query"); row.Add(query);
            row.AddManipulator(new ContextualMenuManipulator(evt =>
            {
                if (!(row.userData is SavedFilterNode node)) return;
                if (node.Entry == null)
                {
                    evt.menu.AppendAction("Add current filter here…", _ => EditSavedFilter(group: node.Group),
                        CanSaveCurrentFilter ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
                    if (node.Group.Length > 0) evt.menu.AppendAction("Rename group…", _ => EditSavedFilterGroup(node));
                    evt.menu.AppendAction("Duplicate group", _ => ComponentTableSavedFilters.DuplicateGroup(node.Group));
                    if (node.Group.Length > 0)
                    {
                        evt.menu.AppendSeparator();
                        evt.menu.AppendAction(node.Count == 0 ? "Delete group" : "Delete group and filters", _ => ComponentTableSavedFilters.RemoveGroup(node.Group));
                    }
                    return;
                }
                var entry = node.Entry; var currentQuery = _query;
                evt.menu.AppendAction("Update from current filter", _ => ComponentTableSavedFilters.Save(entry.Id, entry.Name, currentQuery, entry.Group),
                    CanSaveCurrentFilter ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
                evt.menu.AppendAction("Rename…", _ => EditSavedFilter(entry, renameOnly: true));
                evt.menu.AppendAction("Duplicate filter", _ => ComponentTableSavedFilters.Duplicate(entry.Id));
                foreach (var group in new[] { "" }.Concat(ComponentTableSavedFilters.Groups()))
                    evt.menu.AppendAction("Move to group/" + SavedFilterGroupLabel(group), _ => MoveSavedFilter(entry, group),
                        string.Equals(entry.Group, group, StringComparison.OrdinalIgnoreCase) ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
                evt.menu.AppendAction("Move to group/New group…", _ => { EditSavedFilter(entry); _savedFilterGroup.schedule.Execute(() => { _savedFilterGroup.Focus(); _savedFilterGroup.SelectAll(); }); });
                evt.menu.AppendAction("Copy filter", _ => EditorGUIUtility.systemCopyBuffer = entry.Query);
                evt.menu.AppendSeparator(); evt.menu.AppendAction("Delete", _ => ComponentTableSavedFilters.Remove(entry.Id));
            }));
            return row;
        }

        private void BindSavedFilterRow(VisualElement row, int index)
        {
            var node = _savedFiltersList.GetItemDataForIndex<SavedFilterNode>(index); row.userData = node;
            row.EnableInClassList("acmp-saved-filter-group", node.Entry == null);
            row.Q<Label>(className: "acmp-saved-filter-name").text = node.Entry?.Name ?? SavedFilterGroupLabel(node.Group);
            row.Q<Label>(className: "acmp-saved-filter-query").text = node.Entry == null ? node.Count + (node.Count == 1 ? " filter" : " filters")
                : node.Entry.Query.Replace('\n', ' ').Replace('\r', ' ');
            row.tooltip = node.Entry == null ? SavedFilterGroupLabel(node.Group) : node.Entry.Name + "\n" + node.Entry.Query;
        }

        private void CaptureCollapsedSavedFilterGroups()
        {
            if (_savedFiltersList == null || _savedFilterGroups.Count == 0) return;
            // Empty roots have no native expansion state; retain the user's previous choice for them.
            _collapsedSavedFilterGroups = _savedFilterGroups.Where(group =>
                _savedFiltersList.GetItemDataForId<SavedFilterNode>(group.Key).Count == 0
                    ? _collapsedSavedFilterGroups.Contains(group.Value, StringComparer.OrdinalIgnoreCase)
                    : !_savedFiltersList.IsExpanded(group.Key)).Select(group => group.Value).ToList();
        }

        private void RefreshSavedFilters()
        {
            if (_savedFiltersList == null) return;
            var snapshot = EditorPrefs.GetString(ComponentTableSavedFilters.PreferenceKey, "");
            // Asset refreshes do not change these settings and must not interrupt a filter drag.
            if (_savedFiltersSnapshot == snapshot) { UpdateSavedFilterSelection(); return; }
            _savedFiltersSnapshot = snapshot;
            _savedFiltersInteraction?.Cancel();
            CaptureCollapsedSavedFilterGroups();
            _changingSavedFilters = true;
            try
            {
                _savedFiltersList.SetSelectionWithoutNotify(Array.Empty<int>()); _savedFilterGroups.Clear();
                var entries = ComponentTableSavedFilters.All();
                var roots = new List<TreeViewItemData<SavedFilterNode>>(); var itemId = 0;
                var groups = ComponentTableSavedFilters.Groups();
                groups.Insert(0, "");
                var groupedEntries = entries.ToLookup(entry => entry.Group, StringComparer.OrdinalIgnoreCase);
                foreach (var group in groups)
                {
                    var node = new SavedFilterNode { Id = ++itemId, Group = group, Count = groupedEntries[group].Count() };
                    _savedFilterGroups.Add(node.Id, node.Group);
                    var children = groupedEntries[group].Select(entry => { var child = new SavedFilterNode { Id = ++itemId, Group = group, Entry = entry };
                        return new TreeViewItemData<SavedFilterNode>(child.Id, child); }).ToList();
                    roots.Add(new TreeViewItemData<SavedFilterNode>(node.Id, node, children));
                }
                _savedFiltersList.SetRootItems(roots);
                foreach (var group in _savedFilterGroups)
                    if (_collapsedSavedFilterGroups.Contains(group.Value, StringComparer.OrdinalIgnoreCase)) _savedFiltersList.CollapseItem(group.Key, false);
                    else _savedFiltersList.ExpandItem(group.Key, false);
                _savedFiltersList.Rebuild();
                _savedFiltersEmpty.EnableInClassList("acmp-hidden", entries.Count > 0 || roots.Count > 1);
                UpdateSavedFilterGroupMenu(); UpdateSavedFilterSelection();
            }
            finally { _changingSavedFilters = false; }
        }

        private void UpdateSavedFilterGroupMenu()
        {
            _savedFilterGroupMenu.menu.MenuItems().Clear();
            foreach (var group in new[] { "" }.Concat(ComponentTableSavedFilters.Groups()))
                _savedFilterGroupMenu.menu.AppendAction(SavedFilterGroupLabel(group), _ => _savedFilterGroup.value = group,
                    _ => string.Equals(_savedFilterGroup.value.Trim(), group, StringComparison.OrdinalIgnoreCase) ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
        }

        private void UpdateSavedFilterSelection()
        {
            if (_savedFiltersList == null) return;
            _saveCurrentFilter.SetEnabled(CanSaveCurrentFilter);
            _allAssetsFilter.EnableInClassList("acmp-saved-filters-all-active", string.IsNullOrEmpty(_query));
            var selected = _savedFiltersList.selectedItem as SavedFilterNode;
            // Only highlight visible entries; typing a query must not expand a group the user collapsed.
            var index = -1;
            for (var i = 0; i < (_savedFiltersList.itemsSource?.Count ?? 0); i++)
            {
                var node = _savedFiltersList.GetItemDataForIndex<SavedFilterNode>(i);
                if (node.Entry?.Query != _query) continue;
                index = i; if (node.Entry.Id == selected?.Entry?.Id) break;
            }
            if (_savedFiltersList.selectedIndex != index) _savedFiltersList.SetSelectionWithoutNotify(index < 0 ? Array.Empty<int>() : new[] { index });
        }

        private void SetSavedFiltersVisible(bool visible)
        {
            _showSavedFilters = visible;
            if (_savedFiltersSplit == null) return;
            if (visible) _savedFiltersSplit.UnCollapse(); else _savedFiltersSplit.CollapseChild(0);
            _savedFiltersToggle.text = visible ? "‹" : "›";
            _savedFiltersToggle.tooltip = visible ? "Hide saved filters" : "Show saved filters · quickly switch between named searches";
            _savedFiltersToggle.EnableInClassList("acmp-inspector-open", visible);
            EditorPrefs.SetBool(SavedFiltersVisibilityPreferenceKey, visible);
            if (!visible) { _savedFiltersInteraction?.Cancel(); CancelSavedFilterEditor(); }
            QueueGroupLayout();
        }

        private void ApplySavedFilterQuery(string query)
        {
            _query = query ?? ""; _search?.SetValueWithoutNotify(_query);
            DismissCompletion(); ApplyFilter();
        }

        private void EditSavedFilter(ComponentTableSavedFilters.Entry entry = null, string group = null, bool renameOnly = false)
        {
            if (entry == null && !CanSaveCurrentFilter) return;
            SetSavedFiltersVisible(true); _addingSavedFilterGroup = false; _savedFilterRenamingGroup = null; _savedFilterEditingId = entry?.Id;
            _savedFilterEditorTitle.text = entry == null ? "Add filter" : renameOnly ? "Rename filter" : "Move filter";
            _savedFilterEditor.Q<Button>("confirmSavedFilter").text = entry == null ? "Add" : renameOnly ? "Rename" : "Move";
            _savedFilterEditor.EnableInClassList("acmp-saved-filter-renaming", renameOnly);
            _savedFilterName.isReadOnly = entry != null && !renameOnly;
            _savedFilterName.SetValueWithoutNotify(entry?.Name ?? _query.Trim());
            _savedFilterGroup.SetValueWithoutNotify(entry?.Group ?? group ?? ""); _savedFilterGroupRow.EnableInClassList("acmp-hidden", renameOnly);
            _savedFilterDraft.text = entry?.Query ?? _query; _savedFilterDraft.tooltip = _savedFilterDraft.text;
            ShowSavedFilterEditor();
        }

        private void EditSavedFilterGroup(SavedFilterNode group)
        {
            SetSavedFiltersVisible(true); _addingSavedFilterGroup = false; _savedFilterEditingId = null; _savedFilterRenamingGroup = group.Group;
            _savedFilterEditorTitle.text = "Rename group";
            _savedFilterEditor.Q<Button>("confirmSavedFilter").text = "Rename";
            _savedFilterEditor.AddToClassList("acmp-saved-filter-renaming"); _savedFilterName.isReadOnly = false;
            _savedFilterName.SetValueWithoutNotify(SavedFilterGroupLabel(group.Group)); _savedFilterGroupRow.AddToClassList("acmp-hidden");
            _savedFilterDraft.text = group.Count + (group.Count == 1 ? " filter" : " filters"); _savedFilterDraft.tooltip = "";
            ShowSavedFilterEditor();
        }

        private void AddSavedFilterGroup()
        {
            SetSavedFiltersVisible(true); _addingSavedFilterGroup = true; _savedFilterEditingId = _savedFilterRenamingGroup = null;
            _savedFilterEditorTitle.text = "Add group"; _savedFilterEditor.Q<Button>("confirmSavedFilter").text = "Add";
            _savedFilterEditor.AddToClassList("acmp-saved-filter-renaming"); _savedFilterName.isReadOnly = false;
            _savedFilterName.SetValueWithoutNotify(""); _savedFilterGroupRow.AddToClassList("acmp-hidden");
            _savedFilterDraft.text = "Create an empty group."; _savedFilterDraft.tooltip = "";
            ShowSavedFilterEditor();
        }

        private void ShowSavedFilterEditor()
        {
            _savedFilterError.AddToClassList("acmp-hidden"); _savedFilterEditor.RemoveFromClassList("acmp-hidden");
            _savedFilterEditorContent.scrollOffset = Vector2.zero; DismissCompletion(); UpdateSavedFilterGroupMenu();
            _savedFilterName.schedule.Execute(() => { _savedFilterName.Focus(); _savedFilterName.SelectAll(); });
        }

        private void MoveSavedFilter(ComponentTableSavedFilters.Entry entry, string group)
        {
            var problem = ComponentTableSavedFilters.Move(entry.Id, group);
            if (problem == null) return;
            EditSavedFilter(entry, group); _savedFilterGroup.SetValueWithoutNotify(group);
            _savedFilterError.text = problem; _savedFilterError.RemoveFromClassList("acmp-hidden");
        }

        private void CommitSavedFilter()
        {
            var problem = _addingSavedFilterGroup ? ComponentTableSavedFilters.AddGroup(_savedFilterName.value)
                : _savedFilterRenamingGroup != null ? ComponentTableSavedFilters.RenameGroup(_savedFilterRenamingGroup, _savedFilterName.value)
                : ComponentTableSavedFilters.Save(_savedFilterEditingId, _savedFilterName.value, _savedFilterDraft.text, _savedFilterGroup.value);
            _savedFilterError.text = problem ?? ""; _savedFilterError.EnableInClassList("acmp-hidden", problem == null);
            if (problem == null) CancelSavedFilterEditor();
        }

        private void ToggleSavedFilterGroup(SavedFilterNode node)
        {
            if (node.Count == 0) return;
            if (_savedFiltersList.IsExpanded(node.Id)) _savedFiltersList.CollapseItem(node.Id, false);
            else _savedFiltersList.ExpandItem(node.Id, false);
            UpdateSavedFilterSelection();
        }

        private sealed class SavedFiltersInteraction : PointerManipulator
        {
            private readonly ComponentsTableWindow _window;
            private SavedFilterNode _pressed;
            private int _pointer = -1;
            private Vector2 _start, _position;
            private bool _moved, _dragging;
            private VisualElement _dropTarget;
            private string _dropGroup;
            private Label _ghost;
            private IVisualElementScheduledItem _expand, _scroll;
            internal bool IsActive => _pressed != null;

            internal SavedFiltersInteraction(ComponentsTableWindow window) { _window = window; }
            protected override void RegisterCallbacksOnTarget()
            {
                target.RegisterCallback<PointerDownEvent>(Down, TrickleDown.TrickleDown);
                target.RegisterCallback<PointerMoveEvent>(Move, TrickleDown.TrickleDown);
                target.RegisterCallback<PointerUpEvent>(Up, TrickleDown.TrickleDown);
                target.RegisterCallback<PointerCaptureOutEvent>(CaptureOut);
                target.RegisterCallback<PointerCancelEvent>(Cancelled);
                target.RegisterCallback<DetachFromPanelEvent>(Detached);
            }
            protected override void UnregisterCallbacksFromTarget()
            {
                Cancel();
                target.UnregisterCallback<PointerDownEvent>(Down, TrickleDown.TrickleDown);
                target.UnregisterCallback<PointerMoveEvent>(Move, TrickleDown.TrickleDown);
                target.UnregisterCallback<PointerUpEvent>(Up, TrickleDown.TrickleDown);
                target.UnregisterCallback<PointerCaptureOutEvent>(CaptureOut);
                target.UnregisterCallback<PointerCancelEvent>(Cancelled);
                target.UnregisterCallback<DetachFromPanelEvent>(Detached);
            }

            private static VisualElement Row(VisualElement element, bool includeArrow = false)
            {
                for (var current = element; current != null; current = current.parent)
                {
                    if (current.ClassListContains("acmp-saved-filter-row")) return current;
                    if (includeArrow && current.ClassListContains("unity-collection-view__item"))
                        return current.Q(className: "acmp-saved-filter-row");
                }
                return null;
            }

            private void Down(PointerDownEvent evt)
            {
                if (evt.button != 0 || !(Row(evt.target as VisualElement)?.userData is SavedFilterNode node)) return;
                Cancel(); _pressed = node; _pointer = evt.pointerId; _start = _position = evt.position;
                _window._savedFiltersList.Focus();
                target.CapturePointer(_pointer); evt.StopPropagation(); evt.PreventDefault();
            }

            private void Move(PointerMoveEvent evt)
            {
                if (_pressed == null || evt.pointerId != _pointer) return;
                _position = evt.position;
                if ((_position - _start).sqrMagnitude > 25) _moved = true;
                if (_moved && !_dragging && _pressed.Entry != null)
                {
                    _dragging = true;
                    _ghost = new Label(_pressed.Entry.Name) { pickingMode = PickingMode.Ignore, enableRichText = false, usageHints = UsageHints.DynamicTransform };
                    _ghost.AddToClassList("acmp-saved-filter-drag-label"); _window.rootVisualElement.Add(_ghost);
                    _scroll = target.schedule.Execute(Scroll).Every(30);
                }
                if (_dragging)
                {
                    var local = _window.rootVisualElement.WorldToLocal(_position) + new Vector2(12, 12);
                    _ghost.style.translate = new Translate(local.x, local.y, 0);
                    UpdateDropTarget();
                }
                evt.StopPropagation(); evt.PreventDefault();
            }

            private void UpdateDropTarget()
            {
                var row = Row(target.panel?.Pick(_position), true);
                var node = row?.userData as SavedFilterNode;
                var element = row;
                var group = node?.Group;
                if (_window._allAssetsFilter.worldBound.Contains(_position)) { element = _window._allAssetsFilter; group = ""; }
                if (group == null || string.Equals(group, _pressed.Entry.Group, StringComparison.OrdinalIgnoreCase))
                { element = null; group = null; }
                if (_dropTarget == element) return;
                _expand?.Pause(); _dropTarget?.RemoveFromClassList("acmp-saved-filter-drop-target");
                _dropTarget = element; _dropGroup = group; _dropTarget?.AddToClassList("acmp-saved-filter-drop-target");
                if (node != null && node.Entry == null && node.Count > 0 && element != null && !_window._savedFiltersList.IsExpanded(node.Id))
                {
                    _expand = target.schedule.Execute(() =>
                    {
                        if (!_dragging || _dropTarget != element) return;
                        _window._savedFiltersList.ExpandItem(node.Id, false);
                        UpdateDropTarget();
                    });
                    _expand.ExecuteLater(500);
                }
            }

            private void Scroll()
            {
                if (!_dragging) return;
                var scroll = _window._savedFiltersList.Q<ScrollView>();
                var bounds = scroll.contentViewport.worldBound;
                if (_position.x < bounds.xMin || _position.x > bounds.xMax) return;
                var delta = _position.y < bounds.yMin + 20 ? -6 : _position.y > bounds.yMax - 20 ? 6 : 0;
                if (delta == 0) return;
                scroll.verticalScroller.value += delta; UpdateDropTarget();
            }

            private void Up(PointerUpEvent evt)
            {
                if (_pressed == null || evt.pointerId != _pointer || evt.button != 0) return;
                var node = _pressed; var dragged = _dragging; var moved = _moved;
                _position = evt.position;
                if (dragged) UpdateDropTarget();
                var group = _dropGroup;
                var releasedOnRow = Row(target.panel?.Pick(_position), true)?.userData is SavedFilterNode released && released.Id == node.Id;
                Cancel();
                if (dragged && group != null) _window.MoveSavedFilter(node.Entry, group);
                else if (!moved && releasedOnRow)
                {
                    if (node.Entry == null) _window.ToggleSavedFilterGroup(node);
                    else
                    {
                        _window._savedFiltersList.SetSelectionByIdWithoutNotify(new[] { node.Id });
                        _window._savedFiltersList.Focus(); _window.ApplySavedFilterQuery(node.Entry.Query);
                    }
                }
                evt.StopPropagation(); evt.PreventDefault();
            }

            private void CaptureOut(PointerCaptureOutEvent evt) { if (evt.pointerId == _pointer) Cancel(); }
            private void Cancelled(PointerCancelEvent evt) => Cancel();
            private void Detached(DetachFromPanelEvent evt) => Cancel();
            internal void Cancel()
            {
                var pointer = _pointer; _pointer = -1; _pressed = null; _dragging = _moved = false;
                _dropGroup = null; _dropTarget?.RemoveFromClassList("acmp-saved-filter-drop-target"); _dropTarget = null;
                _expand?.Pause(); _scroll?.Pause(); _ghost?.RemoveFromHierarchy(); _ghost = null;
                if (pointer >= 0 && target.HasPointerCapture(pointer)) target.ReleasePointer(pointer);
            }
        }

        private void CancelSavedFilterEditor()
        {
            _savedFilterEditor?.AddToClassList("acmp-hidden"); _addingSavedFilterGroup = false; _savedFilterEditingId = null; _savedFilterRenamingGroup = null;
        }
    }
}
