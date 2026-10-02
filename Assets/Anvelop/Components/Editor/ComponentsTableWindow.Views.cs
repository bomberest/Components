using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        [Serializable] private sealed class ViewColumn
        {
            public string Key;
            public float Width;
            public bool Visible;
        }

        [Serializable] private sealed class TableView
        {
            public string Id, Name, ScriptGuid, ContainerPath, Query;
            public List<ViewColumn> Columns = new List<ViewColumn>();
            public List<string> Order = new List<string>();
            public string ComponentOrder = "";
            public List<string> Pins = new List<string>();
            public bool PinAsset = true, Descending;
            public string Sort = "asset";
            public Vector2 Scroll;
        }

        [Serializable] private sealed class TableViews
        {
            public List<TableView> Tabs = new List<TableView>();
            public string Active;
        }

        internal static string ViewsPreferenceKey => "Anvelop.Components.Table.Views." + Application.dataPath;
        internal static string ViewsVisibilityPreferenceKey => ViewsPreferenceKey + ".Visible";
        internal static string ViewTabWidthPreferenceKey => ViewsPreferenceKey + ".Width";
        private TableViews _views;
        private int _viewTabWidth = 160;
        private bool _showViewTabs = true;
        private VisualElement _viewTabsBar;
        private Button _viewTabsToggle;
        private bool _applyingView, _restoreViewColumns;
        private ScrollView _viewTabsScroll;
        private ViewTabsInteraction _viewTabsInteraction;
        private IVisualElementScheduledItem _viewSave;
        private TableView ActiveView => _views?.Tabs.FirstOrDefault(view => view.Id == _views.Active);

        private void LoadViews()
        {
            _showViewTabs = EditorPrefs.GetBool(ViewsVisibilityPreferenceKey, true);
            _viewTabWidth = Mathf.Clamp(EditorPrefs.GetInt(ViewTabWidthPreferenceKey, 160), 80, 360);
            try { _views = JsonUtility.FromJson<TableViews>(EditorPrefs.GetString(ViewsPreferenceKey, "")); }
            catch (ArgumentException) { _views = null; }
            if (_views?.Tabs == null) _views = new TableViews();
            _views.Tabs.RemoveAll(view => view == null || string.IsNullOrEmpty(view.Id));
            if (_views.Tabs.Count == 0) return;
            if (ActiveView == null) _views.Active = _views.Tabs[0].Id;
            ApplyViewFields(ActiveView);
        }

        private VisualElement ConfigureViewTabs(VisualElement root)
        {
            if (_views == null) _views = new TableViews();
            if (_views.Tabs.Count == 0)
            {
                var view = new TableView { Id = Guid.NewGuid().ToString("N"), Name = _script != null ? AssetTypeLabel(_script) : "Table" };
                _views.Tabs.Add(view); _views.Active = view.Id;
                CaptureView(view);
            }
            var controls = new VisualElement { name = "tableViewControls" }; controls.AddToClassList("acmp-view-controls"); root.Add(controls);
            _viewTabsToggle = new Button(() => SetViewTabsVisible(!_showViewTabs)) { name = "toggleTableViews" };
            _viewTabsToggle.AddToClassList("acmp-view-toggle"); controls.Add(_viewTabsToggle);
            var content = new VisualElement(); content.AddToClassList("acmp-view-controls-content"); controls.Add(content);
            var bar = _viewTabsBar = new VisualElement { name = "tableViews" }; bar.AddToClassList("acmp-view-tabs");
            _viewTabsScroll = new ScrollView(ScrollViewMode.Horizontal) { name = "tableViewTabs",
                horizontalScrollerVisibility = ScrollerVisibility.Hidden, verticalScrollerVisibility = ScrollerVisibility.Hidden };
            _viewTabsScroll.AddToClassList("acmp-view-tabs-scroll"); bar.Add(_viewTabsScroll);
            content.Add(bar);
            SetViewTabsVisible(_showViewTabs);
            _viewTabsInteraction = new ViewTabsInteraction(this); _viewTabsScroll.AddManipulator(_viewTabsInteraction);
            RebuildViewTabs();
            return content;
        }

        private void RebuildViewTabs()
        {
            if (_viewTabsScroll == null) return;
            _viewTabsInteraction?.Cancel();
            _viewTabsScroll.Clear();
            foreach (var view in _views.Tabs)
            {
                var tab = new Button { text = view.Name, name = "tableView:" + view.Id, userData = view };
                tab.AddToClassList("acmp-view-tab"); tab.EnableInClassList("acmp-view-tab-active", view.Id == _views.Active);
                tab.style.width = tab.style.minWidth = tab.style.maxWidth = _viewTabWidth;
                tab.tooltip = view.Name + "\n" + (view.Query ?? "");
                var close = new Button(() => CloseView(view)) { text = "×", name = "closeTableView:" + view.Id, tooltip = "Close tab" };
                close.SetEnabled(_views.Tabs.Count > 1);
                if (_views.Tabs.Count == 1) close.tooltip = "The last tab cannot be closed";
                close.AddToClassList("acmp-view-close"); tab.Add(close);
                tab.AddManipulator(new ContextualMenuManipulator(evt =>
                {
                    evt.menu.AppendAction("Rename…", _ => RenameView(tab, view));
                    evt.menu.AppendAction("Duplicate", _ => DuplicateView(view));
                    evt.menu.AppendSeparator();
                    evt.menu.AppendAction("Close", _ => CloseView(view),
                        _ => _views.Tabs.Count > 1 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
                }));
                _viewTabsScroll.Add(tab);
            }
            var add = new Button(() => DuplicateView(ActiveView)) { text = "+", name = "addTableView", tooltip = "New tab from the current view" };
            add.AddToClassList("acmp-view-add"); _viewTabsScroll.Add(add);
            RebuildMenuBar();
        }

        private void SetViewTabsVisible(bool visible)
        {
            _showViewTabs = visible; _viewTabsInteraction?.Cancel();
            _viewTabsBar?.EnableInClassList("acmp-hidden", !visible);
            if (_viewTabsToggle != null)
            {
                _viewTabsToggle.text = visible ? "▴" : "▾";
                _viewTabsToggle.tooltip = visible ? "Hide tabs" : "Show tabs";
            }
            EditorPrefs.SetBool(ViewsVisibilityPreferenceKey, visible);
        }

        private void RenameActiveView()
        {
            SetViewTabsVisible(true);
            var tab = _viewTabsScroll.Q<Button>("tableView:" + ActiveView.Id);
            RenameView(tab, ActiveView);
        }

        private void ShowViewTabWidth() => UnityEditor.PopupWindow.Show(_menuBar.Q<UnityEditor.UIElements.ToolbarMenu>("tableMenu:Tabs").worldBound, new ViewTabWidthPopup(this));

        private void SetViewTabWidth(int width)
        {
            _viewTabWidth = Mathf.Clamp(width, 80, 360);
            EditorPrefs.SetInt(ViewTabWidthPreferenceKey, _viewTabWidth);
            foreach (var tab in _viewTabsScroll.Query<Button>(className: "acmp-view-tab").ToList())
                tab.style.width = tab.style.minWidth = tab.style.maxWidth = _viewTabWidth;
        }

        private sealed class ViewTabWidthPopup : PopupWindowContent
        {
            private readonly ComponentsTableWindow _owner;
            internal ViewTabWidthPopup(ComponentsTableWindow owner) { _owner = owner; }
            public override Vector2 GetWindowSize() => new Vector2(220, 88);
            public override void OnGUI(Rect rect) { }
            public override void OnOpen()
            {
                var root = editorWindow.rootVisualElement; ComponentsTableThemes.Apply(root);
                root.style.paddingLeft = root.style.paddingRight = root.style.paddingTop = root.style.paddingBottom = 8;
                var field = new IntegerField("Tab width") { name = "viewTabWidth", value = _owner._viewTabWidth, tooltip = "Width in pixels (80–360)" };
                field.labelElement.style.minWidth = field.labelElement.style.width = 75; root.Add(field);
                var hint = ComponentsEditorUI.Text("80–360 px · applies to all tabs", "acmp-muted"); hint.style.fontSize = 10; root.Add(hint);
                var actions = new VisualElement(); actions.style.flexDirection = FlexDirection.Row; actions.style.justifyContent = Justify.FlexEnd; actions.style.marginTop = 8;
                actions.Add(ComponentsEditorUI.Button("Cancel", () => editorWindow.Close()));
                Action apply = () => { _owner.SetViewTabWidth(field.value); editorWindow.Close(); };
                var button = ComponentsEditorUI.Button("Apply", apply, true); button.name = "applyTabWidth"; actions.Add(button); root.Add(actions);
                field.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode == KeyCode.Escape) editorWindow.Close();
                    else if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter) apply();
                    else return;
                    evt.StopPropagation(); evt.PreventDefault();
                });
                field.schedule.Execute(() => { field.Focus(); field.SelectAll(); });
            }
        }

        private void CaptureView(TableView view)
        {
            if (view == null) return;
            view.ScriptGuid = _script != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(_script)) : "";
            view.ContainerPath = _containerPath; view.Query = _query;
            view.Pins = new List<string>(_pinnedColumnKeys); view.PinAsset = _pinAssetNames;
            view.Sort = _sortColumn; view.Descending = _sortDescending;
            if (_table == null) return;
            if (view.Columns == null) view.Columns = new List<ViewColumn>();
            foreach (var column in _table.columns)
            {
                var state = view.Columns.FirstOrDefault(item => item.Key == column.name);
                if (state == null) { state = new ViewColumn { Key = column.name }; view.Columns.Add(state); }
                state.Width = column.width.value / TableScale; state.Visible = column.visible;
            }
            view.Order = new List<string>(_displayColumnKeys);
            view.ComponentOrder = ComponentOrderSettings.instance.Fingerprint;
            view.Scroll = _table.Q<ScrollView>().scrollOffset / TableScale;
        }

        private void SaveActiveView()
        {
            if (_applyingView || ActiveView == null) return;
            CaptureView(ActiveView); PersistViews();
        }

        private void PersistViews()
        {
            if (_views == null || _views.Tabs.Count == 0) return;
            var json = JsonUtility.ToJson(_views);
            if (EditorPrefs.GetString(ViewsPreferenceKey, "") != json) EditorPrefs.SetString(ViewsPreferenceKey, json);
        }

        private void QueueViewSave()
        {
            if (_applyingView || _viewTabsScroll == null || ActiveView == null) return;
            if (_viewSave == null) _viewSave = rootVisualElement.schedule.Execute(SaveActiveView);
            _viewSave.ExecuteLater(250);
        }

        private void ApplyViewFields(TableView view)
        {
            _script = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(view.ScriptGuid ?? ""));
            _containerPath = view.ContainerPath; _query = view.Query ?? "";
            _pinnedColumnKeys = new List<string>(view.Pins ?? new List<string>()); _pinAssetNames = view.PinAsset;
            _sortColumn = view.Sort ?? "asset"; _sortDescending = view.Descending;
            _sortRowsRequested = true;
            _restoreViewColumns = true;
        }

        private void SwitchView(TableView view)
        {
            if (view == null || view.Id == _views.Active) return;
            FinishViewEditing(); SaveActiveView(); _viewSave?.Pause();
            var script = _script; var path = _containerPath;
            _applyingView = true;
            try
            {
                _views.Active = view.Id; ApplyViewFields(view);
                _selected.Clear(); _selectedCells.Clear(); _cellAnchor = _activeCell = null;
                CancelRowDrag(); _savedFiltersInteraction?.Cancel(); CancelSavedFilterEditor();
                ReleaseDetails(); ReleaseCellDraft(); ResetStructureCache();
                ConfigureAssetTypes(); ConfigureContainers();
                _search.SetValueWithoutNotify(_query); DismissCompletion();
                Refresh(script != _script || path != _containerPath);
                RebuildViewTabs();
            }
            finally { _applyingView = false; }
            RestoreViewScroll(view); PersistViews(); _table.Focus();
        }

        private void FinishViewEditing(bool focusTable = true)
        {
            EndAssetNameEdit(true, false);
            if (focusTable) _table?.Focus();
            foreach (var cell in _cells.Where(cell => cell.Editing).ToArray()) cell.EndEdit();
        }

        private void RestoreViewColumns()
        {
            _displayColumnKeys = _table.columns.Select(column => column.name).ToList();
            var view = ActiveView;
            if (!_restoreViewColumns || view == null) return;
            foreach (var column in _table.columns)
            {
                var state = view.Columns?.FirstOrDefault(item => item.Key == column.name);
                if (state == null) continue;
                if (state.Width > 0) column.width = Mathf.Clamp(state.Width * TableScale, column.minWidth.value, column.maxWidth.value);
                column.visible = state.Visible;
            }
            var order = view.ComponentOrder == ComponentOrderSettings.instance.Fingerprint ? view.Order : null;
            var desired = (order ?? new List<string>()).Where(_displayColumnKeys.Contains)
                .Concat(_displayColumnKeys).Distinct().ToList();
            for (var index = 0; index < desired.Count; index++)
            {
                var from = _displayColumnKeys.IndexOf(desired[index]);
                if (from == index) continue;
                _table.columns.ReorderDisplay(from, index);
                _displayColumnKeys.RemoveAt(from); _displayColumnKeys.Insert(index, desired[index]);
            }
            _restoreViewColumns = false;
        }

        private void RestoreViewScroll(TableView view)
        {
            var offset = view.Scroll * TableScale;
            rootVisualElement.schedule.Execute(() =>
            {
                if (ActiveView != view || _table == null) return;
                _table.Q<ScrollView>().scrollOffset = offset; UpdatePinnedNames(); QueueGroupLayout();
            }).ExecuteLater(30);
        }

        private void DuplicateView(TableView source)
        {
            FinishViewEditing(); SaveActiveView();
            var copy = JsonUtility.FromJson<TableView>(JsonUtility.ToJson(source));
            copy.Id = Guid.NewGuid().ToString("N");
            copy.Name = ComponentTableSavedFilters.UniqueName(source.Name, _views.Tabs.Select(view => view.Name));
            _views.Tabs.Insert(_views.Tabs.IndexOf(source) + 1, copy);
            SwitchView(copy);
        }

        private void CloseView(TableView view)
        {
            if (_views.Tabs.Count <= 1 || view == null || !_views.Tabs.Contains(view)) return;
            SaveActiveView();
            var index = _views.Tabs.IndexOf(view);
            if (view.Id == _views.Active) SwitchView(_views.Tabs[index == 0 ? 1 : index - 1]);
            _views.Tabs.Remove(view); RebuildViewTabs(); PersistViews();
        }

        private void RenameView(Button tab, TableView view)
        {
            var field = new TextField { value = view.Name, name = "renameTableView" };
            field.AddToClassList("acmp-view-rename");
            var index = tab.parent.IndexOf(tab); tab.parent.Insert(index, field); tab.style.display = DisplayStyle.None;
            var closed = false;
            Action<bool> finish = apply =>
            {
                if (closed) return; closed = true;
                if (apply && !string.IsNullOrWhiteSpace(field.value))
                    view.Name = ComponentTableSavedFilters.UniqueName(field.value.Trim(), _views.Tabs.Where(item => item != view).Select(item => item.Name));
                RebuildViewTabs(); PersistViews();
            };
            field.RegisterCallback<FocusOutEvent>(_ => finish(true));
            field.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter && evt.keyCode != KeyCode.Escape) return;
                finish(evt.keyCode != KeyCode.Escape); evt.StopPropagation(); evt.PreventDefault();
            });
            field.schedule.Execute(() => { field.Focus(); field.SelectAll(); });
        }

        private bool ViewShortcut(KeyDownEvent evt)
        {
            if (ActiveView == null) return false;
            if (evt.ctrlKey && evt.keyCode == KeyCode.Tab)
            {
                var index = _views.Tabs.IndexOf(ActiveView);
                SwitchView(_views.Tabs[(index + (evt.shiftKey ? _views.Tabs.Count - 1 : 1)) % _views.Tabs.Count]);
            }
            else if ((evt.ctrlKey || evt.commandKey) && evt.keyCode == KeyCode.T) DuplicateView(ActiveView);
            else if ((evt.ctrlKey || evt.commandKey) && evt.keyCode == KeyCode.W) CloseView(ActiveView);
            else return false;
            evt.StopPropagation(); evt.PreventDefault(); return true;
        }

        private sealed class ViewTabsInteraction : PointerManipulator
        {
            private readonly ComponentsTableWindow _window;
            private Button _pressed, _drop;
            private int _pointer = -1;
            private Vector2 _start;
            private bool _dragging, _after;
            internal bool IsActive => _pressed != null;
            internal ViewTabsInteraction(ComponentsTableWindow window) { _window = window; }
            protected override void RegisterCallbacksOnTarget()
            {
                target.RegisterCallback<PointerDownEvent>(Down, TrickleDown.TrickleDown);
                target.RegisterCallback<PointerMoveEvent>(Move, TrickleDown.TrickleDown);
                target.RegisterCallback<PointerUpEvent>(Up, TrickleDown.TrickleDown);
                target.RegisterCallback<PointerCaptureOutEvent>(Lost);
                target.RegisterCallback<PointerCancelEvent>(Cancelled);
                target.RegisterCallback<DetachFromPanelEvent>(Detached);
            }
            protected override void UnregisterCallbacksFromTarget()
            {
                Cancel(); target.UnregisterCallback<PointerDownEvent>(Down, TrickleDown.TrickleDown);
                target.UnregisterCallback<PointerMoveEvent>(Move, TrickleDown.TrickleDown);
                target.UnregisterCallback<PointerUpEvent>(Up, TrickleDown.TrickleDown);
                target.UnregisterCallback<PointerCaptureOutEvent>(Lost);
                target.UnregisterCallback<PointerCancelEvent>(Cancelled);
                target.UnregisterCallback<DetachFromPanelEvent>(Detached);
            }
            private static Button Tab(VisualElement element)
            {
                for (var current = element; current != null; current = current.parent)
                {
                    if (current.ClassListContains("acmp-view-close")) return null;
                    if (current is Button button && button.ClassListContains("acmp-view-tab")) return button;
                }
                return null;
            }
            private void Down(PointerDownEvent evt)
            {
                var tab = Tab(evt.target as VisualElement);
                if (evt.button == 2 && tab != null)
                { _window.CloseView((TableView)tab.userData); evt.StopPropagation(); evt.PreventDefault(); return; }
                if (evt.button != 0 || tab == null) return;
                var view = tab.userData;
                _window._table.Focus();
                tab = _window._viewTabsScroll.Query<Button>(className: "acmp-view-tab").ToList().FirstOrDefault(item => item.userData == view);
                if (tab == null) return;
                Cancel(); _pressed = tab; _start = evt.position; _pointer = evt.pointerId;
                target.CapturePointer(_pointer); evt.StopPropagation(); evt.PreventDefault();
            }
            private void Move(PointerMoveEvent evt)
            {
                if (_pressed == null || evt.pointerId != _pointer) return;
                _dragging |= ((Vector2)evt.position - _start).sqrMagnitude > 25;
                if (_dragging)
                {
                    ClearDrop(); _drop = Tab(target.panel.Pick(evt.position));
                    if (_drop == _pressed) _drop = null;
                    if (_drop != null)
                    {
                        _after = evt.position.x > _drop.worldBound.center.x;
                        _drop.AddToClassList(_after ? "acmp-view-drop-after" : "acmp-view-drop-before");
                    }
                }
                evt.StopPropagation(); evt.PreventDefault();
            }
            private void Up(PointerUpEvent evt)
            {
                if (_pressed == null || evt.pointerId != _pointer || evt.button != 0) return;
                var view = (TableView)_pressed.userData; var destination = _drop?.userData as TableView;
                var dragging = _dragging; var after = _after;
                var clicked = Tab(target.panel.Pick(evt.position))?.userData == view;
                Cancel();
                if (dragging && destination != null)
                {
                    _window._views.Tabs.Remove(view);
                    var index = _window._views.Tabs.IndexOf(destination) + (after ? 1 : 0);
                    _window._views.Tabs.Insert(index, view); _window.RebuildViewTabs(); _window.SaveActiveView();
                }
                else if (!dragging && clicked) _window.SwitchView(view);
                evt.StopPropagation(); evt.PreventDefault();
            }
            private void Lost(PointerCaptureOutEvent evt) { if (evt.pointerId == _pointer) Cancel(); }
            private void Cancelled(PointerCancelEvent evt) => Cancel();
            private void Detached(DetachFromPanelEvent evt) => Cancel();
            private void ClearDrop()
            { _drop?.RemoveFromClassList("acmp-view-drop-before"); _drop?.RemoveFromClassList("acmp-view-drop-after"); _drop = null; }
            internal void Cancel()
            {
                var pointer = _pointer; _pointer = -1; _pressed = null; _dragging = false; ClearDrop();
                if (pointer >= 0 && target.HasPointerCapture(pointer)) target.ReleasePointer(pointer);
            }
        }
    }
}
