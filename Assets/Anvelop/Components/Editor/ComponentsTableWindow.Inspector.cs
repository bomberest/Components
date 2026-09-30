using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        private enum InspectorTab { Rows, Shared }

        [SerializeField] private InspectorTab _inspectorTab;
        // The shared value the pane can inspect; kept so the tab survives reloads.
        [SerializeField] private ComponentsAsset _sharedSource;
        [SerializeField] private string _sharedTypeName;
        private VisualElement _inspectorTabs;
        private Button _rowTab;
        private Button _sharedTab;
        // Component the row pane should expand and scroll to after it is (re)built.
        private Type _inspectorReveal;

        private Type SharedType => string.IsNullOrEmpty(_sharedTypeName) ? null : Type.GetType(_sharedTypeName, false);

        /// <summary>Builds the Row / Shared value tab strip above the Inspector pane.</summary>
        private void ConfigureInspectorTabs(VisualElement pane)
        {
            _inspectorTabs = new VisualElement { name = "inspectorTabs" };
            _inspectorTabs.AddToClassList("acmp-inspector-tabs");
            _rowTab = new Button(() => SelectInspectorTab(InspectorTab.Rows)) { text = "Inspector" };
            _rowTab.name = "inspectorTab";
            _rowTab.AddToClassList("acmp-inspector-tab");
            _sharedTab = new Button(() => SelectInspectorTab(InspectorTab.Shared)) { text = "Shared Inspector" };
            _sharedTab.name = "sharedInspectorTab";
            _sharedTab.AddToClassList("acmp-inspector-tab");
            _inspectorTabs.Add(_rowTab);
            _inspectorTabs.Add(_sharedTab);
            pane.Add(_inspectorTabs);
            UpdateInspectorTabs();
        }

        private void UpdateInspectorTabs()
        {
            if (_rowTab == null || _sharedTab == null) return;
            _rowTab.EnableInClassList("acmp-inspector-tab-active", _inspectorTab == InspectorTab.Rows);
            _sharedTab.EnableInClassList("acmp-inspector-tab-active", _inspectorTab == InspectorTab.Shared);
            _sharedTab.SetEnabled(_sharedSource != null);
            _sharedTab.text = _sharedSource == null ? "Shared Inspector" : "Shared Inspector · " + _sharedSource.name;
            _sharedTab.tooltip = _sharedSource == null
                ? "Double-click a shared cell, or use Sharing / Open source in its menu, to inspect a source"
                : AssetDatabase.GetAssetPath(_sharedSource);
            _rowTab.tooltip = "Components of the selected assets";
        }

        /// <summary>
        /// Switches the pane between the selected rows and a shared value source.
        /// Revealing also uncollapses the pane, which Open source always does.
        /// </summary>
        private void SelectInspectorTab(InspectorTab tab, bool reveal = false)
        {
            if (tab == InspectorTab.Shared && _sharedSource == null) return;
            var changed = _inspectorTab != tab;
            _inspectorTab = tab;
            if (reveal) SetInspectorVisible(true);
            UpdateInspectorTabs();
            if (changed || reveal) ShowDetails();
        }

        /// <summary>
        /// Points the Inspector pane at one component of the selected rows. Selecting
        /// cells or a column never opens the pane: only Edit…, a shared source and the
        /// pane toggle reveal it, and the component is revealed whenever it is visible.
        /// </summary>
        private void ShowComponentInspector(Type type)
        {
            if (type == null) return;
            SelectInspectorTab(InspectorTab.Rows);
            _inspectorReveal = type;
            ShowDetails();
            RevealDetailsComponent(type);
        }

        /// <summary>
        /// Clicking a cell keeps the row selection and points the Inspector pane at that
        /// component. A group that already contains the clicked row is kept, like Edit…;
        /// otherwise the clicked row is shown on its own.
        /// </summary>
        private void ShowCellInspector(CellBinding binding)
        {
            var owner = binding?.Target?.Owner;
            if (owner == null) return;
            // Updating the row inspector must not discard Ctrl/Shift cell selections.
            if (!_selected.Contains(owner)) SetSelection(new[] { owner }, preserveCells: true);
            ShowComponentInspector(binding.Target.ComponentType);
        }

        /// <summary>
        /// Shows a shared component's source asset in the table's own pane. Only the
        /// explicit Open source commands reveal the pane; activating a shared cell
        /// switches the tab and leaves the pane exactly as the user left it.
        /// </summary>
        internal void ShowSharedSource(ComponentsAsset source, Type type, bool reveal = true)
        {
            if (source == null) return;
            _sharedSource = source;
            _sharedTypeName = type?.AssemblyQualifiedName;
            Selection.activeObject = source;
            EditorGUIUtility.PingObject(source);
            SelectInspectorTab(InspectorTab.Shared, reveal);
        }

        private string DetailsKey()
        {
            var container = _containerPath ?? string.Empty;
            if (_inspectorTab == InspectorTab.Shared && _sharedSource != null)
                return "shared:" + container + ":" + _sharedSource.GetInstanceID() + ":" + (_sharedTypeName ?? string.Empty);
            return "rows:" + container + ":" + string.Join(",", _selected.Where(asset => asset != null).Select(asset => asset.GetInstanceID()));
        }

        /// <summary>The shared tab: the source asset's own Components, read through the same editor.</summary>
        private void ShowSharedDetails()
        {
            var source = _sharedSource;
            _details.Add(ComponentsEditorUI.Text("Shared source · " + source.name, "acmp-section-title"));
            _details.Add(ComponentsEditorUI.Text(AssetDatabase.GetAssetPath(source), "acmp-muted"));
            var path = SourceContainerPath(source);
            if (path == null)
            {
                _details.Add(new HelpBox($"{source.name} has no Components container to inspect.", HelpBoxMessageType.Info));
                return;
            }
            _selectionObject = new SerializedObject(source);
            var property = ComponentRequirementsValidator.FindContainer(_selectionObject, path);
            if (property == null)
            {
                _details.Add(new HelpBox($"Components field not found: {path}", HelpBoxMessageType.Info));
                return;
            }
            property.isExpanded = true;
            _details.Add(ComponentsMultiEditor.CreateGUI(property, null, false, (source, type) => ShowSharedSource(source, type)));
            RevealDetailsComponent(SharedType);
        }

        /// <summary>The container a shared source exposes; assets use their own field name.</summary>
        private string SourceContainerPath(Object source)
        {
            var paths = ComponentContainerPaths.Find(source.GetType());
            if (paths.Count == 0) return null;
            return paths.Contains(_containerPath) ? _containerPath : paths[0];
        }

        /// <summary>Expands and scrolls to one component row once the pane has built it.</summary>
        private void RevealDetailsComponent(Type type)
        {
            if (type == null || _details == null) return;
            _details.schedule.Execute(() =>
            {
                var row = _details.Query<VisualElement>(className: "acmp-row").ToList()
                    .FirstOrDefault(element => element.userData as Type == type);
                if (row?.Q<Foldout>() is Foldout foldout) foldout.value = true;
                if (row != null) _details.ScrollTo(row);
            });
        }
    }
}
