using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Anvelop.Components.Editor;
using Anvelop.Components.Samples;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Tests
{
    [Serializable]
    public sealed class MathProbeComponent : IComponent
    {
        public double number;
        public string text = "999";
        public bool flag = true;
        public FilterProbeMode mode = FilterProbeMode.Auto;
        public int[] numbers = { 5, 6 };
        public Object reference;
    }

    public sealed class ComponentsTableMathTests
    {
        private ComponentsTableWindow window;
        private WeaponAsset[] assets;
        private ComponentsAsset source;
        private string folder;
        private bool hadConsolePreference;
        private bool consolePreference;
        private bool hadViewsPreference;
        private string viewsPreference;
        private ListView Messages => window.rootVisualElement.Q<ListView>("tableConsoleMessages");
        private ToolbarMenu SelectionMenu => window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Selection");
        private static readonly string[] Operations = { "Sum", "Average", "Minimum", "Maximum", "Median", "Count" };

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics.");
            hadConsolePreference = EditorPrefs.HasKey(ComponentsTableWindow.ConsolePreferenceKey);
            consolePreference = EditorPrefs.GetBool(ComponentsTableWindow.ConsolePreferenceKey);
            EditorPrefs.SetBool(ComponentsTableWindow.ConsolePreferenceKey, false);
            hadViewsPreference = EditorPrefs.HasKey(ComponentsTableWindow.ViewsPreferenceKey);
            viewsPreference = EditorPrefs.GetString(ComponentsTableWindow.ViewsPreferenceKey);
            EditorPrefs.DeleteKey(ComponentsTableWindow.ViewsPreferenceKey);
            folder = "Assets/MathTest_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring(7));
            var values = new[] { -2d, 1.5, 2.5, 10 };
            assets = values.Select((value, index) =>
            {
                var asset = ScriptableObject.CreateInstance<WeaponAsset>();
                asset.ComponentsContainer.Add<MathProbeComponent>().number = value;
                asset.ComponentsContainer.Add<Cost>().Amount = index;
                AssetDatabase.CreateAsset(asset, folder + "/Row" + index + ".asset");
                return asset;
            }).ToArray();
            source = ScriptableObject.CreateInstance<ComponentsAsset>();
            source.Container.Add<MathProbeComponent>().number = 10;
            AssetDatabase.CreateAsset(source, folder + "/Source.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[3] }, "_componentsContainer", typeof(MathProbeComponent), source, true, true);
            window = ScriptableObject.CreateInstance<ComponentsTableWindow>();
            using (var serialized = new SerializedObject(window))
            {
                serialized.FindProperty("_script").objectReferenceValue = MonoScript.FromScriptableObject(assets[0]);
                serialized.FindProperty("_containerPath").stringValue = "_componentsContainer";
                serialized.FindProperty("_query").stringValue = folder;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            window.ShowUtility(); window.position = new Rect(80, 80, 1100, 600); window.CreateGUI();
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null) window.Close();
            if (hadViewsPreference) EditorPrefs.SetString(ComponentsTableWindow.ViewsPreferenceKey, viewsPreference);
            else EditorPrefs.DeleteKey(ComponentsTableWindow.ViewsPreferenceKey);
            if (folder != null) AssetDatabase.DeleteAsset(folder);
            if (hadConsolePreference) EditorPrefs.SetBool(ComponentsTableWindow.ConsolePreferenceKey, consolePreference);
            else EditorPrefs.DeleteKey(ComponentsTableWindow.ConsolePreferenceKey);
        }

        [UnityTest]
        public IEnumerator Charts_NumericCellSelectionPreservesGapsAndSharedValues_AndRefreshIsExplicit()
        {
            assets[2].ComponentsContainer.TryGet(out MathProbeComponent second); second.reference = assets[1];
            Select(Cell(assets[0]), Cell(assets[2]), Cell(assets[3]),
                new ComponentTableCell(assets[0], typeof(Cost), "_amount"), new ComponentTableCell(assets[3], typeof(Cost), "_amount"),
                Cell(assets[0], "text"), Cell(assets[2], "reference"), Cell(assets[0], "numbers"));
            var before = assets.Select(asset => EditorJsonUtility.ToJson(asset)).ToArray();
            ComponentTableChartWindow chart = null;
            try
            {
                SelectionMenu.menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Charts/Bar chart…").Execute();
                yield return WaitFor(() => (chart = Resources.FindObjectsOfTypeAll<ComponentTableChartWindow>().SingleOrDefault())?.rootVisualElement.Q("selectionChart")?.worldBound.width > 0);
                var data = chart.Data;
                CollectionAssert.AreEqual(new[] { "1", "2", "3" }, data.Labels);
                Assert.AreEqual(2, data.Series.Count); Assert.AreEqual(1, data.Skipped);
                CollectionAssert.AreEqual(new double?[] { -2, 2.5, 10 }, data.Series.Single(series => series.Name.Contains("Number")).Values);
                CollectionAssert.AreEqual(new double?[] { 0, null, 3 }, data.Series.Single(series => series.Name.Contains("Cost")).Values);
                Assert.IsTrue(data.LabelColumns.Any(column => column.Values[1] == "Row1"), "Reference labels use asset names.");
                var label = chart.rootVisualElement.Q<PopupField<int>>("chartLabels");
                label.value = data.LabelColumns.FindIndex(column => column.Name.Contains("Reference")) + 1;
                yield return null; yield return null;
                StringAssert.Contains("Row1", string.Join(" ", chart.rootVisualElement.Query<Label>(className: "acmp-chart-axis").ToList().Select(item => item.text)));
                Select(Cell(assets[1]));
                CollectionAssert.AreEqual(new[] { "1", "2", "3" }, chart.Data.Labels, "Changing the table selection must not silently change an open chart.");
                var refresh = chart.rootVisualElement.Q<Button>("chartRefresh");
                Click(refresh);
                CollectionAssert.AreEqual(new[] { "1" }, chart.Data.Labels);
                CollectionAssert.AreEqual(before, assets.Select(asset => EditorJsonUtility.ToJson(asset)));
            }
            finally { if (chart != null) chart.Close(); }
        }

        [UnityTest]
        public IEnumerator Charts_OnlySelectedCellsAndColumnsParticipate_AssetRowsNeverExpand()
        {
            var table = window.rootVisualElement.Q<MultiColumnListView>();
            table.SetSelection(new[] { 1, 3 }); Select();
            Assert.AreEqual(0, window.BuildChartData(window.GetContext()).Series.Count);
            Assert.AreEqual(0, window.BuildChartData(window.GetContext()).Labels.Length);
            var menu = new DropdownMenu(); window.BuildAssetMenu(menu, assets[1]);
            var action = menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Charts/Line chart…");
            action.UpdateActionStatus(null); Assert.AreEqual(DropdownMenuAction.Status.Disabled, action.status);
            action = SelectionMenu.menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Charts/Line chart…");
            action.UpdateActionStatus(null); Assert.AreEqual(DropdownMenuAction.Status.Disabled, action.status);
            Select(ComponentTableCell.AssetName(assets[1]), ComponentTableCell.AssetName(assets[3]));
            var names = window.BuildChartData(window.GetContext());
            Assert.AreEqual(0, names.Series.Count, "Selected names must never add unselected numeric fields.");
            Assert.AreEqual(1, names.LabelColumns.Count);
            Select(new ComponentTableCell(assets[1], typeof(Cost), "_amount"), new ComponentTableCell(assets[3], typeof(Cost), "_amount"));
            ComponentTableChartWindow chart = null;
            try
            {
                menu = new DropdownMenu(); window.BuildAssetMenu(menu, assets[0]);
                menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Charts/Line chart…").Execute();
                yield return WaitFor(() => (chart = Resources.FindObjectsOfTypeAll<ComponentTableChartWindow>().SingleOrDefault())?.rootVisualElement.Q("selectionChart")?.worldBound.width > 0);
                CollectionAssert.AreEqual(new[] { "1", "2" }, chart.Data.Labels);
                Assert.AreEqual(1, chart.Data.Series.Count);
                CollectionAssert.AreEqual(new double?[] { 1, 3 }, chart.Data.Series[0].Values);
                Assert.AreEqual(2, window.GetContext().SelectedCells.Count);
                chart.Close(); chart = null;
                SelectionMenu.menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Select column").Execute();
                var column = window.BuildChartData(window.GetContext());
                Assert.AreEqual(4, column.Labels.Length); Assert.AreEqual(1, column.Series.Count);
                CollectionAssert.AreEqual(new double?[] { 0, 1, 2, 3 }, column.Series[0].Values);
                SelectionMenu.menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Charts/Pie chart…").Execute();
                yield return WaitFor(() => (chart = Resources.FindObjectsOfTypeAll<ComponentTableChartWindow>().SingleOrDefault())?.rootVisualElement.Q("selectionChart")?.worldBound.width > 0);
                Assert.AreEqual(1, chart.Data.Series.Count);
                CollectionAssert.AreEqual(new[] { "0", "1", "2", "3" }, chart.DisplayData.Labels);
                CollectionAssert.AreEqual(new double?[] { 1, 1, 1, 1 }, chart.DisplayData.Series[0].Values);
                Assert.AreEqual(DisplayStyle.None, chart.rootVisualElement.Q<HelpBox>("chartMessage").resolvedStyle.display);
            }
            finally { if (chart != null) chart.Close(); }
        }

        [UnityTest]
        public IEnumerator Charts_CountTextAndReferenceValuesByAssetName_RightClickNeverAddsUnselectedCells()
        {
            for (var index = 0; index < 3; index++)
            { assets[index].ComponentsContainer.TryGet(out MathProbeComponent probe); probe.reference = index < 2 ? assets[2] : assets[1]; }
            Select(Cell(assets[0], "reference"), Cell(assets[1], "reference"), Cell(assets[2], "reference"));
            ComponentTableChartWindow chart = null;
            try
            {
                var menu = new DropdownMenu(); window.BuildCellMenu(menu, Cell(assets[1], "reference"));
                menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Charts/Bar chart…").Execute();
                yield return WaitFor(() => (chart = Resources.FindObjectsOfTypeAll<ComponentTableChartWindow>().SingleOrDefault())?.rootVisualElement.Q("selectionChart")?.worldBound.width > 0);
                Assert.IsTrue(chart.DisplayData.Counts);
                CollectionAssert.AreEqual(new[] { "Row2", "Row1" }, chart.DisplayData.Labels);
                CollectionAssert.AreEqual(new double?[] { 2, 1 }, chart.DisplayData.Series[0].Values);
                assets[1].name = assets[2].name;
                var sameNames = window.BuildChartData(window.GetContext()).Prepare(-1, 1, true, ComponentTableChartSort.SelectionOrder);
                Assert.AreEqual(2, sameNames.Labels.Length, "Different referenced assets with the same name must remain distinct categories.");
                CollectionAssert.AreEqual(new double?[] { 2, 1 }, sameNames.Series[0].Values);
                chart.Close(); chart = null;
                menu = new DropdownMenu(); window.BuildCellMenu(menu, Cell(assets[2], "text"));
                menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Charts/Line chart…").Execute();
                yield return WaitFor(() => (chart = Resources.FindObjectsOfTypeAll<ComponentTableChartWindow>().SingleOrDefault())?.rootVisualElement.Q("selectionChart")?.worldBound.width > 0);
                CollectionAssert.AreEqual(new[] { "Row2", "Row2" }, chart.DisplayData.Labels);
                CollectionAssert.AreEqual(new double?[] { 2, 1 }, chart.DisplayData.Series[0].Values);
                Assert.AreEqual(3, window.GetContext().SelectedCells.Count);
                Assert.IsTrue(window.GetContext().SelectedCells.All(cell => cell.Target.Path == "reference"));
            }
            finally { if (chart != null) chart.Close(); }
        }

        [UnityTest]
        public IEnumerator Charts_HandleEmptyNegativeZeroAndHugeValues_AndAllThreeViewsRenderInLightTheme()
        {
            var data = new ComponentTableChartData { Labels = new[] { "First", "Second" } };
            data.Series.Add(new ComponentTableChartData.ValueSeries { Name = "Negative", Values = new double?[] { -1, 2 } });
            data.Series.Add(new ComponentTableChartData.ValueSeries { Name = "Zero", Values = new double?[] { 0, 0 } });
            data.Series.Add(new ComponentTableChartData.ValueSeries { Name = "Huge", Values = new double?[] { double.MaxValue, double.MaxValue } });
            var previousTheme = ComponentsTableThemes.Current.Id;
            ComponentTableChartWindow chart = null;
            try
            {
                ComponentsTableThemes.Set("vscode-light");
                chart = ComponentTableChartWindow.Open(window, data, 2);
                yield return WaitFor(() => chart.rootVisualElement.Q("selectionChart")?.worldBound.height > 0);
                chart.rootVisualElement.Q<Toggle>("chartGroupValues").value = false;
                StringAssert.Contains("non-negative", chart.rootVisualElement.Q<HelpBox>("chartMessage").text);
                chart.rootVisualElement.Q<PopupField<int>>("chartSeries").value = 1;
                StringAssert.Contains("positive value", chart.rootVisualElement.Q<HelpBox>("chartMessage").text);
                chart.rootVisualElement.Q<PopupField<int>>("chartSeries").value = 2;
                foreach (var kind in ComponentTableChartWindow.Kinds)
                {
                    chart.rootVisualElement.Q<PopupField<string>>("chartType").value = kind;
                    yield return null; yield return null;
                    Assert.AreEqual(DisplayStyle.None, chart.rootVisualElement.Q<HelpBox>("chartMessage").resolvedStyle.display);
                    Assert.Greater(chart.rootVisualElement.Q("selectionChart").worldBound.height, 100);
                    Assert.IsTrue(chart.rootVisualElement.ClassListContains("acmp-light"));
                }
                chart.Close(); chart = ComponentTableChartWindow.Open(window, new ComponentTableChartData(), 0);
                yield return WaitFor(() => chart.rootVisualElement.Q<HelpBox>("chartMessage")?.resolvedStyle.display == DisplayStyle.Flex);
                StringAssert.Contains("Select numeric cells", chart.rootVisualElement.Q<HelpBox>("chartMessage").text);
                Select(); window.rootVisualElement.Q<MultiColumnListView>().ClearSelection();
                var action = SelectionMenu.menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Charts/Bar chart…");
                action.UpdateActionStatus(null); Assert.AreEqual(DropdownMenuAction.Status.Disabled, action.status);
            }
            finally { if (chart != null) chart.Close(); ComponentsTableThemes.Set(previousTheme); }
        }

        [UnityTest]
        public IEnumerator Charts_GroupingCanBeToggledForEveryBasicChart_AndSortingSurvivesGUIRecreation()
        {
            foreach (var asset in assets.Take(3)) { asset.ComponentsContainer.TryGet(out MathProbeComponent probe); probe.number = asset == assets[2] ? 2 : 1; }
            source.Container.TryGet(out MathProbeComponent shared); shared.number = 1;
            Select(assets.Select(asset => Cell(asset)).ToArray());
            var before = assets.Select(asset => EditorJsonUtility.ToJson(asset)).ToArray();
            var sharedBefore = EditorJsonUtility.ToJson(source);
            ComponentTableChartWindow chart = null;
            try
            {
                SelectionMenu.menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Charts/Pie chart…").Execute();
                yield return WaitFor(() => (chart = Resources.FindObjectsOfTypeAll<ComponentTableChartWindow>().SingleOrDefault())?.rootVisualElement.Q("selectionChart")?.worldBound.height > 0);
                Assert.IsTrue(chart.rootVisualElement.Q<Toggle>("chartGroupValues").value);
                CollectionAssert.AreEqual(new[] { "1", "2" }, chart.DisplayData.Labels);
                CollectionAssert.AreEqual(new double?[] { 3, 1 }, chart.DisplayData.Series[0].Values);
                Assert.IsFalse(chart.rootVisualElement.Q("chartLabels").enabledSelf);
                yield return null; yield return null;
                StringAssert.Contains("75%", string.Join(" ", chart.rootVisualElement.Query<Label>(name: "chartLegendLabel").ToList().Select(label => label.text)));
                chart.rootVisualElement.Q<Toggle>("chartGroupValues").value = false;
                CollectionAssert.AreEqual(new[] { "1", "2", "3", "4" }, chart.DisplayData.Labels);
                CollectionAssert.AreEqual(new double?[] { 1, 1, 2, 1 }, chart.DisplayData.Series[0].Values);
                foreach (var kind in ComponentTableChartWindow.Kinds)
                {
                    chart.rootVisualElement.Q<PopupField<string>>("chartType").value = kind;
                    chart.rootVisualElement.Q<Toggle>("chartGroupValues").value = false;
                    chart.rootVisualElement.Q<PopupField<ComponentTableChartSort>>("chartSort").value = ComponentTableChartSort.Descending;
                    CollectionAssert.AreEqual(new double?[] { 2, 1, 1, 1 }, chart.DisplayData.Series[0].Values);
                    chart.rootVisualElement.Q<Toggle>("chartGroupValues").value = true;
                    CollectionAssert.AreEqual(new[] { "2", "1" }, chart.DisplayData.Labels);
                    CollectionAssert.AreEqual(new double?[] { 1, 3 }, chart.DisplayData.Series[0].Values);
                    chart.rootVisualElement.Q<PopupField<ComponentTableChartSort>>("chartSort").value = ComponentTableChartSort.Ascending;
                    CollectionAssert.AreEqual(new[] { "1", "2" }, chart.DisplayData.Labels);
                    yield return null;
                }
                chart.CreateGUI(); yield return null; yield return null;
                CollectionAssert.AreEqual(new double?[] { 3, 1 }, chart.DisplayData.Series[0].Values);
                CollectionAssert.AreEqual(before, assets.Select(asset => EditorJsonUtility.ToJson(asset)));
                Assert.AreEqual(sharedBefore, EditorJsonUtility.ToJson(source));
            }
            finally { if (chart != null) chart.Close(); }
            var special = new ComponentTableChartData();
            special.Series.Add(new ComponentTableChartData.ValueSeries { Name = "Number", Values = new double?[] { 0, -1, 0, -1, null, double.NaN, double.PositiveInfinity } });
            var prepared = special.Prepare(0, 0, true, ComponentTableChartSort.Ascending);
            CollectionAssert.AreEqual(new[] { "-1", "0" }, prepared.Labels);
            CollectionAssert.AreEqual(new double?[] { 2, 2 }, prepared.Series[0].Values);
        }

        [Test]
        public void Charts_GroupingAndNumericSortingKeepColumnsAlignedAndSkipNonFiniteValues()
        {
            var data = new ComponentTableChartData { Labels = new[] { "Private0", "Private1", "Private2", "Private3", "Private4" } };
            data.Series.Add(new ComponentTableChartData.ValueSeries { Name = "A", Values = new double?[] { 5, 1, 1, -2, null } });
            data.Series.Add(new ComponentTableChartData.ValueSeries { Name = "B", Values = new double?[] { null, 5, null, 5, double.NaN } });
            data.LabelColumns.Add(new ComponentTableChartData.LabelsColumn { Name = "Chosen", Values = new[] { "a", "b", "c", "d", "e" } });
            var grouped = data.Prepare(-1, 0, true, ComponentTableChartSort.Ascending);
            CollectionAssert.AreEqual(new[] { "-2", "1", "5" }, grouped.Labels);
            CollectionAssert.AreEqual(new double?[] { 1, 2, 1 }, grouped.Series[0].Values);
            CollectionAssert.AreEqual(new double?[] { 0, 0, 2 }, grouped.Series[1].Values);
            CollectionAssert.AreEqual(new[] { "5", "1", "-2" }, data.Prepare(0, 0, true, ComponentTableChartSort.Descending).Labels);
            var sorted = data.Prepare(-1, 1, false, ComponentTableChartSort.Ascending);
            CollectionAssert.AreEqual(new[] { "d", "b", "c", "a", "e" }, sorted.Labels);
            CollectionAssert.AreEqual(new double?[] { -2, 1, 1, 5, null }, sorted.Series[0].Values);
            CollectionAssert.AreEqual(new double?[] { 5, 5, null, null, null }, sorted.Series[1].Values);
            CollectionAssert.AreEqual(new[] { "1", "2", "3", "4", "5" }, data.Prepare(0, 0, false, ComponentTableChartSort.SelectionOrder).Labels);
            CollectionAssert.AreEqual(new[] { "a", "b", "c", "d", "e" }, data.LabelColumns[0].Values);
        }

        [UnityTest]
        public IEnumerator Charts_AssetNamesAppearOnlyAsExplicitlySelectedLabels_AndOnlyBasicMenusRemain()
        {
            Select(Cell(assets[0]), Cell(assets[2]));
            var selectionCharts = SelectionMenu.menu.MenuItems().OfType<DropdownMenuAction>().Where(action => action.name.StartsWith("Charts/"));
            CollectionAssert.AreEqual(new[] { "Charts/Bar chart…", "Charts/Line chart…", "Charts/Pie chart…" }, selectionCharts.Select(action => action.name));
            var menu = new DropdownMenu(); window.BuildCellMenu(menu, Cell(assets[0]));
            Assert.AreEqual(3, menu.MenuItems().OfType<DropdownMenuAction>().Count(action => action.name.StartsWith("Charts/")));
            ComponentTableChartWindow chart = null;
            try
            {
                chart = ComponentTableChartWindow.Open(window, window.BuildChartData(window.GetContext()), 0);
                yield return WaitFor(() => chart.rootVisualElement.Q("selectionChart")?.worldBound.width > 0);
                Assert.AreEqual(0, chart.Data.LabelColumns.Count);
                CollectionAssert.AreEqual(new[] { "1", "2" }, chart.DisplayData.Labels);
                Assert.IsFalse(chart.rootVisualElement.Query<Label>().ToList().Any(label => label.text.Contains("Row0") || label.text.Contains("Row2")));
                Select(Cell(assets[0]), Cell(assets[2]), ComponentTableCell.AssetName(assets[2]));
                Click(chart.rootVisualElement.Q<Button>("chartRefresh"));
                Assert.AreEqual(1, chart.Data.LabelColumns.Count);
                CollectionAssert.AreEqual(new string[] { null, "Row2" }, chart.Data.LabelColumns[0].Values);
                CollectionAssert.AreEqual(new[] { "1", "2" }, chart.DisplayData.Labels);
                chart.rootVisualElement.Q<PopupField<int>>("chartLabels").value = 1;
                CollectionAssert.AreEqual(new[] { "—", "Row2" }, chart.DisplayData.Labels);
                chart.rootVisualElement.Q<PopupField<ComponentTableChartSort>>("chartSort").value = ComponentTableChartSort.Descending;
                CollectionAssert.AreEqual(new[] { "Row2", "—" }, chart.DisplayData.Labels);
                chart.CreateGUI();
                CollectionAssert.AreEqual(new[] { "Row2", "—" }, chart.DisplayData.Labels);
            }
            finally { if (chart != null) chart.Close(); }
        }

        [UnityTest]
        public IEnumerator MathMenu_CalculatesAllOperations_IncludingSharedValues_WithoutEditingAssets()
        {
            var before = assets.Select(asset => EditorJsonUtility.ToJson(asset)).ToArray();
            var sharedBefore = EditorJsonUtility.ToJson(source);
            Select(assets.Select(asset => Cell(asset)).Concat(new[]
            {
                Cell(assets[0], "text"), Cell(assets[0], "flag"), Cell(assets[0], "mode"), Cell(assets[0], "numbers")
            }).ToArray());
            Assert.IsFalse(window.GetContext().SelectedCells[3].CanEdit, "Shared numbers remain read-only.");
            CollectionAssert.AreEqual(Operations.Select(name => "Math/" + name), SelectionMenu.menu.MenuItems()
                .OfType<DropdownMenuAction>().Where(action => Operations.Any(name => action.name == "Math/" + name)).Select(action => action.name));
            var results = new[] { "12", "3", "-2", "10", "2", "4" };
            for (var index = 0; index < Operations.Length; index++)
            {
                var action = Action(SelectionMenu.menu, Operations[index]);
                action.UpdateActionStatus(null);
                Assert.AreEqual(DropdownMenuAction.Status.Normal, action.status);
                action.Execute();
                Assert.IsTrue(window.ConsoleVisible);
                Assert.AreEqual("Math / " + Operations[index] + ": " + results[index] + " (4 numeric cells; 4 skipped)", LastMessage());
            }
            yield return WaitFor(() => Messages.Query<Label>("consoleMessage").ToList().Any(label => label.text == LastMessage()));
            CollectionAssert.AreEqual(before, assets.Select(asset => EditorJsonUtility.ToJson(asset)));
            Assert.AreEqual(sharedBefore, EditorJsonUtility.ToJson(source));
        }

        [Test]
        public void MathMenu_DisablesEmptyAndNonNumericSelections_AndUsesCurrentSelection()
        {
            var action = Action(SelectionMenu.menu, "Sum");
            foreach (var cells in new[] { Array.Empty<ComponentTableCell>(), new[] { Cell(assets[0], "text"), Cell(assets[0], "flag"), Cell(assets[0], "mode") } })
            {
                Select(cells);
                action.UpdateActionStatus(null);
                Assert.AreEqual(DropdownMenuAction.Status.Disabled, action.status);
                action.Execute();
                Assert.AreEqual(0, Messages.itemsSource.Count);
            }
            Select(new ComponentTableCell(assets[2], typeof(Cost), "_amount"));
            action.UpdateActionStatus(null);
            Assert.AreEqual(DropdownMenuAction.Status.Normal, action.status);
            action.Execute();
            Assert.AreEqual("Math / Sum: 2 (1 numeric cell)", LastMessage());
            Select(Cell(assets[1]));
            action.Execute();
            Assert.AreEqual("Math / Sum: 1.5 (1 numeric cell)", LastMessage());
        }

        [Test]
        public void ContextMath_PreservesSelectionInsideIt_AndUsesOnlyClickedCellOutsideIt()
        {
            var selected = new[] { Cell(assets[0]), Cell(assets[1]) };
            Select(selected);
            var menu = new DropdownMenu();
            window.BuildCellMenu(menu, selected[1]);
            CollectionAssert.AreEqual(Operations.Select(name => "Math/" + name), menu.MenuItems()
                .OfType<DropdownMenuAction>().Where(action => Operations.Any(name => action.name == "Math/" + name)).Select(action => action.name));
            Action(menu, "Sum").Execute();
            Assert.AreEqual("Math / Sum: -0.5 (2 numeric cells)", LastMessage());
            Assert.AreEqual(2, window.GetContext().SelectedCells.Count);

            menu = new DropdownMenu();
            window.BuildCellMenu(menu, Cell(assets[2]));
            Assert.AreEqual(2, window.GetContext().SelectedCells.Count, "Opening a menu must not replace the selection.");
            Action(menu, "Sum").Execute();
            Assert.AreEqual("Math / Sum: 2.5 (1 numeric cell)", LastMessage());
            CollectionAssert.AreEqual(new[] { assets[2] }, window.GetContext().SelectedCells.Select(cell => cell.Owner));

            menu = new DropdownMenu();
            window.BuildCellMenu(menu, Cell(assets[0], "text"));
            var action = Action(menu, "Sum");
            action.UpdateActionStatus(null);
            Assert.AreEqual(DropdownMenuAction.Status.Disabled, action.status);
            action.Execute();
            Assert.AreEqual(2, Messages.itemsSource.Count);
        }

        [Test]
        public void Math_HandlesOddMedian_SingleZero_AndInvariantCulture()
        {
            Select(Cell(assets[0]), Cell(assets[1]), Cell(assets[3]));
            Action(SelectionMenu.menu, "Median").Execute();
            Assert.AreEqual("Math / Median: 1.5 (3 numeric cells)", LastMessage());
            var culture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                Select(Cell(assets[1]));
                Action(SelectionMenu.menu, "Average").Execute();
                Assert.AreEqual("Math / Average: 1.5 (1 numeric cell)", LastMessage());
                Select(new ComponentTableCell(assets[0], typeof(Cost), "_amount"));
                foreach (var name in Operations)
                {
                    Action(SelectionMenu.menu, name).Execute();
                    Assert.AreEqual("Math / " + name + ": " + (name == "Count" ? "1" : "0") + " (1 numeric cell)", LastMessage());
                }
            }
            finally { CultureInfo.CurrentCulture = culture; }
        }

        [Test]
        public void CellExtension_UsesMatchingSelectionForValidationAndExecution_InBothMenus()
        {
            ComponentsTableContext received = null;
            ComponentsTableContext validated = null;
            using (ComponentsTableExtensions.RegisterCellCommand("Math/Test range", context =>
            {
                received = context;
                var values = context.SelectedCells.Select(cell => cell.TryGetNumber(out var value) ? value : double.NaN).ToArray();
                context.ShowConsole(); context.Log("Range: " + (values.Max() - values.Min()).ToString(CultureInfo.InvariantCulture));
            }, context =>
            {
                validated = context;
                return context.SelectedCells.All(cell => cell.TryGetNumber(out _));
            }, refreshAfterExecute: false))
            {
                var items = SelectionMenu.menu.MenuItems().OfType<DropdownMenuAction>().ToArray();
                var action = Action(SelectionMenu.menu, "Test range");
                Assert.Less(Array.IndexOf(items, action), Array.FindIndex(items, item => item.name == "Select in Project"),
                    "Cell operations stay grouped before Project navigation, regardless of their priority.");
                action.UpdateActionStatus(null);
                Assert.AreEqual(DropdownMenuAction.Status.Disabled, action.status);
                action.Execute(); Assert.IsNull(received);
                Select(Cell(assets[0]), Cell(assets[3]));
                action.UpdateActionStatus(null); action.Execute();
                Assert.AreSame(window, received.Window);
                Assert.AreSame(validated, received, "Execution must validate the context passed to the callback.");
                Assert.AreEqual("Range: 12", LastMessage());

                var menu = new DropdownMenu();
                window.BuildCellMenu(menu, Cell(assets[3]));
                Action(menu, "Test range").Execute();
                CollectionAssert.AreEqual(new[] { assets[0], assets[3] }, received.SelectedCells.Select(cell => cell.Owner));
                Assert.AreEqual("Range: 12", LastMessage());
                menu = new DropdownMenu();
                window.BuildCellMenu(menu, Cell(assets[1]));
                Action(menu, "Test range").UpdateActionStatus(null);
                CollectionAssert.AreEqual(new[] { assets[1] }, validated.SelectedCells.Select(cell => cell.Owner));
                Action(menu, "Test range").Execute();
                Assert.AreSame(validated, received);
                Assert.AreEqual("Range: 0", LastMessage());
                CollectionAssert.AreEqual(new[] { assets[1] }, received.SelectedCells.Select(cell => cell.Owner));

                using (ComponentsTableExtensions.Register("Selection/Tests/Menu only", _ => { }))
                {
                    menu = new DropdownMenu(); window.BuildCellMenu(menu, Cell(assets[1]));
                    Assert.IsFalse(menu.MenuItems().OfType<DropdownMenuAction>().Any(item => item.name == "Tests/Menu only"),
                        "Existing menu extensions retain their original scope.");
                }
            }
            Assert.IsFalse(SelectionMenu.menu.MenuItems().OfType<DropdownMenuAction>().Any(item => item.name == "Math/Test range"));
            var after = new DropdownMenu(); window.BuildCellMenu(after, Cell(assets[1]));
            Assert.IsFalse(after.MenuItems().OfType<DropdownMenuAction>().Any(item => item.name == "Math/Test range"));
        }

        [UnityTest]
        public IEnumerator CellExtension_UpdatesEveryWindow_SurvivesGUIRecreation_AndWritesOnlyToItsConsole()
        {
            var other = ScriptableObject.CreateInstance<ComponentsTableWindow>();
            try
            {
                other.ShowUtility(); other.CreateGUI();
                using (ComponentsTableExtensions.RegisterCellCommand("Test count", context => context.Log("Cells: " + context.SelectedCells.Count)))
                {
                    Select(Cell(assets[0]));
                    var action = SelectionMenu.menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Test count");
                    action.UpdateActionStatus(null);
                    Assert.AreEqual(DropdownMenuAction.Status.Normal, action.status);
                    var otherAction = other.rootVisualElement.Q<ToolbarMenu>("tableMenu:Selection").menu.MenuItems()
                        .OfType<DropdownMenuAction>().Single(item => item.name == "Test count");
                    otherAction.UpdateActionStatus(null);
                    Assert.AreEqual(DropdownMenuAction.Status.Disabled, otherAction.status);
                    action.Execute();
                    Assert.AreEqual("Cells: 1", LastMessage());
                    Assert.AreEqual(0, other.rootVisualElement.Q<ListView>("tableConsoleMessages").itemsSource.Count);
                    window.CreateGUI(); yield return null; yield return null;
                    action = SelectionMenu.menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Test count");
                    action.Execute();
                    Assert.AreEqual(2, Messages.itemsSource.Count);
                    Assert.AreEqual("Cells: 1", LastMessage());
                }
                Assert.IsFalse(other.rootVisualElement.Q<ToolbarMenu>("tableMenu:Selection").menu.MenuItems()
                    .OfType<DropdownMenuAction>().Any(item => item.name == "Test count"));
            }
            finally { other.Close(); }
        }

        [Test]
        public void CellExtension_CanEditSelectionAtomicallyWithUndo_AndReceivesClickedMissingFields()
        {
            using (ComponentsTableExtensions.RegisterCellCommand("Tests/Increment", context =>
            {
                Assert.IsNull(context.SetSelectedValues(cell =>
                {
                    cell.TryGetValue(out var value); return checked((int)value + 1);
                }));
            }, context => context.SelectedCells.All(cell => cell.CanEdit && cell.ValueType == typeof(int))))
            {
                Select(new ComponentTableCell(assets[0], typeof(Cost), "_amount"), new ComponentTableCell(assets[1], typeof(Cost), "_amount"));
                var menu = new DropdownMenu(); window.BuildCellMenu(menu, new ComponentTableCell(assets[0], typeof(Cost), "_amount"));
                menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Tests/Increment").Execute();
                assets[0].ComponentsContainer.TryGet(out Cost first); assets[1].ComponentsContainer.TryGet(out Cost second);
                Assert.AreEqual(1, first.Amount); Assert.AreEqual(2, second.Amount);
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                assets[0].ComponentsContainer.TryGet(out first); assets[1].ComponentsContainer.TryGet(out second);
                Assert.AreEqual(0, first.Amount); Assert.AreEqual(1, second.Amount);
            }
            ComponentsTableContext received = null;
            using (ComponentsTableExtensions.RegisterCellCommand("Tests/Inspect field", context => received = context, refreshAfterExecute: false))
            {
                Select(Cell(assets[0]));
                var menu = new DropdownMenu(); window.BuildCellMenu(menu, Cell(assets[1], "missing"));
                menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Tests/Inspect field").Execute();
                Assert.AreEqual(1, received.SelectedCells.Count);
                Assert.AreSame(assets[1], received.SelectedCells[0].Owner);
                Assert.AreEqual("missing", received.SelectedCells[0].PropertyPath);
                Assert.IsFalse(received.SelectedCells[0].TryGetValue(out _));
            }
        }

        [Test]
        public void Math_SkipsNonFiniteAndMissingValues_AndReportsOverflow()
        {
            assets[0].ComponentsContainer.TryGet(out MathProbeComponent first); first.number = double.NaN;
            assets[1].ComponentsContainer.TryGet(out MathProbeComponent second); second.number = double.PositiveInfinity;
            Select(Cell(assets[0]), Cell(assets[1]), Cell(assets[2]), Cell(assets[3], "missing"));
            Action(SelectionMenu.menu, "Sum").Execute();
            Assert.AreEqual("Math / Sum: 2.5 (1 numeric cell; 3 skipped)", LastMessage());
            first.number = second.number = double.MaxValue;
            Select(Cell(assets[0]), Cell(assets[1]));
            Action(SelectionMenu.menu, "Sum").Execute();
            StringAssert.Contains("outside the supported numeric range", LastMessage());
            using (var serialized = new SerializedObject(window))
                Assert.AreEqual((int)LogType.Warning, serialized.FindProperty("_consoleEntries").GetArrayElementAtIndex(1).FindPropertyRelative("Type").intValue);
        }

        private static ComponentTableCell Cell(WeaponAsset asset, string path = "number") => new ComponentTableCell(asset, typeof(MathProbeComponent), path);

        private void Select(params ComponentTableCell[] cells) => typeof(ComponentsTableWindow)
            .GetField("_selectedCells", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(window, cells.ToList());

        private string LastMessage()
        {
            using (var serialized = new SerializedObject(window))
            {
                var entries = serialized.FindProperty("_consoleEntries");
                return entries.GetArrayElementAtIndex(entries.arraySize - 1).FindPropertyRelative("Message").stringValue;
            }
        }

        private static DropdownMenuAction Action(DropdownMenu menu, string name) => menu.MenuItems()
            .OfType<DropdownMenuAction>().Single(action => action.name == "Math/" + name);

        private static void Click(Button button)
        {
            button.Focus();
            using (var evt = NavigationSubmitEvent.GetPooled()) { evt.target = button; button.SendEvent(evt); }
        }

        private static IEnumerator WaitFor(Func<bool> condition)
        {
            var until = EditorApplication.timeSinceStartup + 5;
            while (!condition() && EditorApplication.timeSinceStartup < until) yield return null;
            Assert.IsTrue(condition(), "Timed out waiting for console output.");
        }
    }
}
