using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    public sealed class ComponentOrderWindow : EditorWindow
    {
        private sealed class Entry
        {
            internal Type Type;
            internal IComponent Sample;
            internal string Error;
            internal string Group => Sample != null ? ComponentsContainer.GetGroup(Sample) : "";
            internal string Name => ObjectNames.NicifyVariableName(Type.Name);
        }
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Entry> _visible = new List<Entry>();
        private ListView _list;
        private ToolbarSearchField _search;
        private Button _reset;
        private Label _hint;
        private bool _refreshQueued;

        [MenuItem("Tools/Anvelop/Components/Component Order")]
        public static void OpenWindow() => GetWindow<ComponentOrderWindow>("Component Order").Show();
        private void OnEnable()
        {
            minSize = new Vector2(520, 320);
            ComponentOrderSettings.Changed += QueueRefresh;
            ComponentsTableThemes.Changed += ThemeChanged;
        }
        private void OnDisable()
        {
            ComponentOrderSettings.Changed -= QueueRefresh;
            ComponentsTableThemes.Changed -= ThemeChanged;
        }
        private void ThemeChanged() => ComponentsTableThemes.Apply(rootVisualElement);
        public void CreateGUI()
        {
            var root = rootVisualElement; root.Clear(); ComponentsTableThemes.Apply(root);
            root.AddToClassList("acmp-component-order-window");
            var toolbar = new Toolbar(); root.Add(toolbar);
            _search = new ToolbarSearchField { name = "componentOrderSearch" };
            _search.RegisterValueChangedCallback(_ => Refresh()); toolbar.Add(_search);
            _reset = new ToolbarButton(() => ComponentOrderSettings.instance.ResetAll()) { text = "Reset all" };
            _reset.name = "resetAllComponentOrders"; _reset.tooltip = "Use the order defined in scripts for every component"; toolbar.Add(_reset);
            var heading = new VisualElement(); heading.AddToClassList("acmp-component-order-heading");
            var titles = new[] { "Component", "Group", "Order", "Script", "" };
            var columns = new[] { "name", "group", "value", "default", "reset" };
            for (var index = 0; index < titles.Length; index++)
            {
                var label = new Label(titles[index]); label.AddToClassList("acmp-component-order-" + columns[index]); heading.Add(label);
            }
            root.Add(heading);
            _list = new ListView(_visible, 32, MakeRow, BindRow)
            {
                name = "componentOrderList", selectionType = SelectionType.Single, reorderable = true,
                reorderMode = ListViewReorderMode.Animated, showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly
            };
            _list.itemIndexChanged += ItemMoved; root.Add(_list);
            _hint = ComponentsEditorUI.Text("Drag components or edit Order. Lower values appear first; ties sort by name.", "acmp-muted");
            _hint.AddToClassList("acmp-component-order-hint"); root.Add(_hint);
            _entries.Clear();
            foreach (var type in ComponentEditorOperations.Types)
            {
                var entry = new Entry { Type = type };
                try { entry.Sample = (IComponent)Activator.CreateInstance(type); }
                catch (Exception exception) { entry.Error = exception.GetBaseException().Message; }
                _entries.Add(entry);
            }
            Refresh();
        }
        private VisualElement MakeRow()
        {
            var row = new VisualElement(); row.AddToClassList("acmp-component-order-row");
            var name = new Label { name = "componentName" }; name.AddToClassList("acmp-component-order-name"); row.Add(name);
            var group = new Label { name = "componentGroup" }; group.AddToClassList("acmp-component-order-group"); row.Add(group);
            var order = new IntegerField { name = "componentOrder", isDelayed = true };
            order.AddToClassList("acmp-component-order-value");
            order.RegisterValueChangedCallback(evt =>
            {
                if (row.userData is Entry entry) ComponentOrderSettings.instance.SetOrder(entry.Type, evt.newValue);
            });
            row.Add(order);
            var script = new Label { name = "scriptOrder" }; script.AddToClassList("acmp-component-order-default"); row.Add(script);
            var reset = ComponentsEditorUI.Button("Reset", () =>
            {
                if (row.userData is Entry entry) ComponentOrderSettings.instance.Reset(entry.Type);
            });
            reset.name = "resetComponentOrder"; reset.AddToClassList("acmp-component-order-reset"); row.Add(reset); return row;
        }
        private void BindRow(VisualElement row, int index)
        {
            var entry = _visible[index]; row.userData = entry; row.name = "componentOrder:" + entry.Type.FullName;
            row.tooltip = entry.Type.FullName + (entry.Error != null ? "\n" + entry.Error : "");
            row.Q<Label>("componentName").text = entry.Name;
            row.Q<Label>("componentGroup").text = entry.Group.Length == 0 ? "Ungrouped" : entry.Group;
            var scriptOrder = entry.Sample is IComponentOrder source ? source.Order : 0;
            row.Q<IntegerField>("componentOrder").SetValueWithoutNotify(ComponentOrderSettings.instance.TryGetOrder(entry.Type, out var custom) ? custom : scriptOrder);
            row.Q<IntegerField>("componentOrder").SetEnabled(entry.Error == null);
            row.Q<Label>("scriptOrder").text = entry.Error != null ? "—" : scriptOrder.ToString();
            var reset = row.Q<Button>("resetComponentOrder");
            reset.SetEnabled(ComponentOrderSettings.instance.TryGetOrder(entry.Type, out _));
            reset.tooltip = "Reset to script order: " + scriptOrder;
        }
        private void QueueRefresh()
        {
            if (_refreshQueued || _list == null) return;
            _refreshQueued = true; rootVisualElement.schedule.Execute(() => { _refreshQueued = false; Refresh(); });
        }
        private void Refresh()
        {
            if (_list == null) return;
            var selected = (_list.selectedItem as Entry)?.Type;
            _entries.Sort((a, b) =>
            {
                var comparison = ComponentOrderSettings.instance.Compare(a.Sample, b.Sample);
                return comparison != 0 ? comparison : StringComparer.Ordinal.Compare(a.Type.FullName, b.Type.FullName);
            });
            var query = _search.value?.Trim() ?? "";
            _visible.Clear(); _visible.AddRange(_entries.Where(entry => query.Length == 0
                || entry.Type.FullName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                || entry.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                || entry.Group.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0));
            _list.reorderable = query.Length == 0; _list.Rebuild();
            var index = _visible.FindIndex(entry => entry.Type == selected);
            _list.SetSelectionWithoutNotify(index < 0 ? Array.Empty<int>() : new[] { index });
            _reset.SetEnabled(ComponentOrderSettings.instance.HasOverrides);
            _hint.text = query.Length == 0 ? "Drag components or edit Order. Lower values appear first; ties sort by name."
                : "Clear search to reorder by dragging. Order and Reset are available while searching.";
        }
        private void ItemMoved(int from, int to)
        {
            if (_visible[to].Error != null)
            {
                Refresh(); return;
            }
            ComponentOrderSettings.instance.Reorder(_visible.Where(entry => entry.Error == null).Select(entry => entry.Sample).ToArray());
        }
    }
}
