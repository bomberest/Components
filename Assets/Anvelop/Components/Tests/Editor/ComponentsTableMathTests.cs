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
                asset.Components.Add<MathProbeComponent>().number = value;
                asset.Components.Add<Cost>().Amount = index;
                AssetDatabase.CreateAsset(asset, folder + "/Row" + index + ".asset");
                return asset;
            }).ToArray();
            source = ScriptableObject.CreateInstance<ComponentsAsset>();
            source.Container.Add<MathProbeComponent>().number = 10;
            AssetDatabase.CreateAsset(source, folder + "/Source.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[3] }, "_components", typeof(MathProbeComponent), source, true, true);
            window = ScriptableObject.CreateInstance<ComponentsTableWindow>();
            using (var serialized = new SerializedObject(window))
            {
                serialized.FindProperty("_script").objectReferenceValue = MonoScript.FromScriptableObject(assets[0]);
                serialized.FindProperty("_containerPath").stringValue = "_components";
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
            assets[2].Components.TryGet(out MathProbeComponent second); second.reference = assets[1];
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
                CollectionAssert.AreEqual(new[] { "Row0", "Row2", "Row3" }, data.Labels);
                Assert.AreEqual(2, data.Series.Count); Assert.AreEqual(1, data.Skipped);
                CollectionAssert.AreEqual(new double?[] { -2, 2.5, 10 }, data.Series.Single(series => series.Name.Contains("Number")).Values);
                CollectionAssert.AreEqual(new double?[] { 0, null, 3 }, data.Series.Single(series => series.Name.Contains("Cost")).Values);
                Assert.IsTrue(data.LabelColumns.Any(column => column.Values[1] == "Row1"), "Reference labels use asset names.");
                var label = chart.rootVisualElement.Q<PopupField<int>>("chartLabels");
                label.value = data.LabelColumns.FindIndex(column => column.Name.Contains("Reference")) + 1;
                yield return null; yield return null;
                StringAssert.Contains("Row1", string.Join(" ", chart.rootVisualElement.Query<Label>(className: "acmp-chart-axis").ToList().Select(item => item.text)));
                Select(Cell(assets[1]));
                CollectionAssert.AreEqual(new[] { "Row0", "Row2", "Row3" }, chart.Data.Labels, "Changing the table selection must not silently change an open chart.");
                var refresh = chart.rootVisualElement.Q<Button>("chartRefresh");
                using (var down = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = refresh.worldBound.center })) refresh.SendEvent(down);
                using (var up = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = refresh.worldBound.center })) refresh.SendEvent(up);
                CollectionAssert.AreEqual(new[] { "Row1" }, chart.Data.Labels);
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
            Assert.IsTrue(names.Counts); Assert.AreEqual(1, names.Series.Count);
            Assert.AreEqual("Count", names.Series[0].Name, "Selected names must never add unselected numeric fields.");
            Select(new ComponentTableCell(assets[1], typeof(Cost), "_amount"), new ComponentTableCell(assets[3], typeof(Cost), "_amount"));
            ComponentTableChartWindow chart = null;
            try
            {
                menu = new DropdownMenu(); window.BuildAssetMenu(menu, assets[0]);
                menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Charts/Line chart…").Execute();
                yield return WaitFor(() => (chart = Resources.FindObjectsOfTypeAll<ComponentTableChartWindow>().SingleOrDefault())?.rootVisualElement.Q("selectionChart")?.worldBound.width > 0);
                CollectionAssert.AreEqual(new[] { "Row1", "Row3" }, chart.Data.Labels);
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
                CollectionAssert.AreEqual(new[] { "0", "1", "2", "3" }, chart.PieData.Labels);
                CollectionAssert.AreEqual(new double?[] { 1, 1, 1, 1 }, chart.PieData.Series[0].Values);
                Assert.AreEqual(DisplayStyle.None, chart.rootVisualElement.Q<HelpBox>("chartMessage").resolvedStyle.display);
            }
            finally { if (chart != null) chart.Close(); }
        }

        [UnityTest]
        public IEnumerator Charts_CountTextAndReferenceValuesByAssetName_RightClickNeverAddsUnselectedCells()
        {
            for (var index = 0; index < 3; index++)
            { assets[index].Components.TryGet(out MathProbeComponent probe); probe.reference = index < 2 ? assets[2] : assets[1]; }
            Select(Cell(assets[0], "reference"), Cell(assets[1], "reference"), Cell(assets[2], "reference"));
            ComponentTableChartWindow chart = null;
            try
            {
                var menu = new DropdownMenu(); window.BuildCellMenu(menu, Cell(assets[1], "reference"));
                menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Charts/Bar chart…").Execute();
                yield return WaitFor(() => (chart = Resources.FindObjectsOfTypeAll<ComponentTableChartWindow>().SingleOrDefault())?.rootVisualElement.Q("selectionChart")?.worldBound.width > 0);
                Assert.IsTrue(chart.Data.Counts);
                CollectionAssert.AreEqual(new[] { "Row2", "Row1" }, chart.Data.Labels);
                CollectionAssert.AreEqual(new double?[] { 2, 1 }, chart.Data.Series[0].Values);
                assets[1].name = assets[2].name;
                var sameNames = window.BuildChartData(window.GetContext());
                Assert.AreEqual(2, sameNames.Labels.Length, "Different referenced assets with the same name must remain distinct categories.");
                CollectionAssert.AreEqual(new double?[] { 2, 1 }, sameNames.Series[0].Values);
                chart.Close(); chart = null;
                menu = new DropdownMenu(); window.BuildCellMenu(menu, Cell(assets[2], "text"));
                menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Charts/Line chart…").Execute();
                yield return WaitFor(() => (chart = Resources.FindObjectsOfTypeAll<ComponentTableChartWindow>().SingleOrDefault())?.rootVisualElement.Q("selectionChart")?.worldBound.width > 0);
                CollectionAssert.AreEqual(new[] { "Row2", "Row2" }, chart.Data.Labels);
                CollectionAssert.AreEqual(new double?[] { 2, 1 }, chart.Data.Series[0].Values);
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
                chart.rootVisualElement.Q<PopupField<string>>("chartPieMode").value = "Values per asset";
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
        public IEnumerator Charts_PieDefaultsToNumericFrequencies_AndOffersValuesPerAsset()
        {
            foreach (var asset in assets.Take(3)) { asset.Components.TryGet(out MathProbeComponent probe); probe.number = asset == assets[2] ? 2 : 1; }
            source.Container.TryGet(out MathProbeComponent shared); shared.number = 1;
            Select(assets.Select(asset => Cell(asset)).ToArray());
            var before = assets.Select(asset => EditorJsonUtility.ToJson(asset)).ToArray();
            var sharedBefore = EditorJsonUtility.ToJson(source);
            ComponentTableChartWindow chart = null;
            try
            {
                SelectionMenu.menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Charts/Pie chart…").Execute();
                yield return WaitFor(() => (chart = Resources.FindObjectsOfTypeAll<ComponentTableChartWindow>().SingleOrDefault())?.rootVisualElement.Q("selectionChart")?.worldBound.height > 0);
                Assert.AreEqual("Value frequencies", chart.rootVisualElement.Q<PopupField<string>>("chartPieMode").value);
                CollectionAssert.AreEqual(new[] { "1", "2" }, chart.PieData.Labels);
                CollectionAssert.AreEqual(new double?[] { 3, 1 }, chart.PieData.Series[0].Values);
                Assert.AreEqual(DisplayStyle.None, chart.rootVisualElement.Q("chartLabels").resolvedStyle.display);
                yield return null; yield return null;
                StringAssert.Contains("75%", string.Join(" ", chart.rootVisualElement.Query<Label>(name: "chartLegendLabel").ToList().Select(label => label.text)));
                chart.rootVisualElement.Q<PopupField<string>>("chartPieMode").value = "Values per asset";
                CollectionAssert.AreEqual(new[] { "Row0", "Row1", "Row2", "Row3" }, chart.PieData.Labels);
                CollectionAssert.AreEqual(new double?[] { 1, 1, 2, 1 }, chart.PieData.Series[0].Values);
                chart.rootVisualElement.Q<PopupField<string>>("chartPieMode").value = "Value frequencies";
                chart.CreateGUI(); yield return null; yield return null;
                CollectionAssert.AreEqual(new double?[] { 3, 1 }, chart.PieData.Series[0].Values);
                CollectionAssert.AreEqual(before, assets.Select(asset => EditorJsonUtility.ToJson(asset)));
                Assert.AreEqual(sharedBefore, EditorJsonUtility.ToJson(source));
            }
            finally { if (chart != null) chart.Close(); }
            var special = ComponentTableChartData.ValueFrequencies(new ComponentTableChartData.ValueSeries
                { Name = "Number", Values = new double?[] { 0, -1, 0, -1, null, double.NaN, double.PositiveInfinity } });
            CollectionAssert.AreEqual(new[] { "-1", "0" }, special.Labels);
            CollectionAssert.AreEqual(new double?[] { 2, 2 }, special.Series[0].Values);
        }

        [Test]
        public void Charts_DistributionCountsBoundariesAndSkipsNonFiniteValues()
        {
            var data = new ComponentTableChartData { Labels = Enumerable.Range(0, 8).Select(index => "Asset" + index).ToArray() };
            data.Series.Add(new ComponentTableChartData.ValueSeries { Name = "Damage", Values = new double?[] { -10, -5, 0, 5, 10, null, double.NaN, double.PositiveInfinity } });
            var analysis = ComponentTableAnalysis.Build(data, 4, 0, 0, 2, -1);
            Assert.AreEqual("", analysis.Message); Assert.AreEqual(5, analysis.Count); Assert.AreEqual(3, analysis.Excluded);
            Assert.AreEqual(-10, analysis.Minimum); Assert.AreEqual(10, analysis.Maximum); Assert.AreEqual(0, analysis.Median);
            Assert.AreEqual(2, analysis.Bins.Length);
            CollectionAssert.AreEqual(new[] { 0, 1 }, analysis.Bins[0].Rows);
            CollectionAssert.AreEqual(new[] { 2, 3, 4 }, analysis.Bins[1].Rows, "Boundary values go into the next bin; maximum belongs to the final bin.");
            Assert.AreEqual(0, analysis.Bins[0].High); Assert.AreEqual(0, analysis.Bins[1].Low);
            Assert.AreEqual(10, analysis.Bins[1].High);
            data.Series[0].Values = Enumerable.Repeat((double?)double.MaxValue, 8).ToArray();
            analysis = ComponentTableAnalysis.Build(data, 4, 0, 0, 50, -1);
            Assert.AreEqual(1, analysis.Bins.Length); Assert.AreEqual(8, analysis.Bins[0].Rows.Length);
            Assert.AreEqual(double.MaxValue, analysis.Median);
            data.Series[0].Values = new double?[] { -double.MaxValue, double.MaxValue, 0, 0, null, null, null, null };
            analysis = ComponentTableAnalysis.Build(data, 4, 0, 0, 10, -1);
            Assert.AreEqual(4, analysis.Bins.Sum(bin => bin.Rows.Length)); Assert.AreEqual(0, analysis.Median);
            Assert.IsTrue(analysis.Bins.All(bin => !double.IsInfinity(bin.Low) && !double.IsInfinity(bin.High)));
            data.Series[0].Values = new double?[] { 1e-300, 2e-300, 3e-300, 4e-300, null, null, null, null };
            analysis = ComponentTableAnalysis.Build(data, 4, 0, 0, 2, -1);
            CollectionAssert.AreEqual(new[] { 2, 2 }, analysis.Bins.Select(bin => bin.Rows.Length));
        }

        [Test]
        public void Charts_RelationshipPairsRows_ProgressionSortsNumericallyAndPreservesGaps()
        {
            var data = new ComponentTableChartData { Labels = new[] { "Level3", "Level1", "Gap", "Level4", "OtherLevel1" } };
            data.Series.Add(new ComponentTableChartData.ValueSeries { Name = "Level", Values = new double?[] { 3, 1, 2, 4, 1 } });
            data.Series.Add(new ComponentTableChartData.ValueSeries { Name = "Health", Values = new double?[] { 30, 10, null, 40, 11 } });
            data.LabelColumns.Add(new ComponentTableChartData.LabelsColumn { Name = "Class", Values = new[] { "A", "A", "A", "B", "A" } });
            var scatter = ComponentTableAnalysis.Build(data, 3, 0, 1, 0, -1);
            Assert.AreEqual(4, scatter.Count); Assert.AreEqual(1, scatter.Excluded);
            CollectionAssert.AreEqual(new[] { 0, 1, 3, 4 }, scatter.Points.Select(point => point.Row));
            Assert.AreEqual(30, scatter.Points[0].Y); Assert.AreEqual("Level3", scatter.Points[0].Label);
            var progression = ComponentTableAnalysis.Build(data, 5, 0, 1, 0, 0);
            CollectionAssert.AreEqual(new[] { 1, 4, 2, 0, 3 }, progression.Points.Select(point => point.Row));
            Assert.IsNull(progression.Points[2].Y, "A missing value interrupts a progression instead of becoming zero or bridging the gap.");
            CollectionAssert.AreEqual(new[] { "A", "B" }, progression.Groups);
            Assert.IsTrue(progression.Paths[0].RepeatedX.Contains(1));
            StringAssert.Contains("not connected", progression.Summary);
            StringAssert.Contains("different", ComponentTableAnalysis.Build(data, 3, 0, 0, 0, -1).Message);
            data.Series[0].Values = new double?[] { 1, null, 2, null, null };
            data.Series[1].Values = new double?[] { null, 1, null, 2, null };
            StringAssert.Contains("both X and Y", ComponentTableAnalysis.Build(data, 3, 0, 1, 0, -1).Message);
            data.Counts = true;
            StringAssert.Contains("numeric cells", ComponentTableAnalysis.Build(data, 4, 0, 1, 0, -1).Message);
        }

        [UnityTest]
        public IEnumerator Charts_AnalysisRendersThousandsOfRows_AndHoverKeepsAssetNames()
        {
            var data = new ComponentTableChartData { Labels = Enumerable.Range(0, 5000).Select(index => "Config " + index).ToArray() };
            data.Series.Add(new ComponentTableChartData.ValueSeries { Name = "Level", Values = Enumerable.Range(0, 5000).Select(index => (double?)index).ToArray() });
            data.Series.Add(new ComponentTableChartData.ValueSeries { Name = "Health", Values = Enumerable.Range(0, 5000).Select(index => (double?)(index * 2)).ToArray() });
            ComponentTableChartWindow chart = null;
            try
            {
                chart = ComponentTableChartWindow.Open(window, data, 3);
                yield return WaitFor(() => chart.rootVisualElement.Q("selectionChart")?.worldBound.height > 100);
                Assert.AreEqual(5000, chart.Analysis.Count);
                var canvas = chart.rootVisualElement.Q("selectionChart");
                var fraction = 2500f / 4999;
                var position = canvas.LocalToWorld(new Vector2(76 + (canvas.contentRect.width - 96) * fraction, canvas.contentRect.height - 62 - (canvas.contentRect.height - 104) * fraction));
                using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = position })) canvas.SendEvent(move);
                StringAssert.Contains("Config 2500", canvas.tooltip); StringAssert.Contains("Level: 2500", canvas.tooltip);
                chart.rootVisualElement.Q<PopupField<string>>("chartType").value = "Progression curve";
                yield return null; yield return null;
                Assert.AreEqual(5000, chart.Analysis.Paths[0].Points.Length);
                chart.rootVisualElement.Q<PopupField<string>>("chartType").value = "Value distribution";
                yield return null; yield return null;
                Assert.AreEqual(50, chart.Analysis.Bins.Length);
                Assert.AreEqual(5000, chart.Analysis.Bins.Sum(bin => bin.Rows.Length));
                chart.rootVisualElement.Q<PopupField<string>>("chartType").value = "Pie chart";
                yield return null; yield return null;
                Assert.AreEqual(5000, chart.PieData.Labels.Length);
                Assert.AreEqual(5000, chart.PieData.Series[0].Values.Sum(value => value ?? 0));
                chart.position = new Rect(chart.position.x, chart.position.y, 560, 380);
                yield return null; yield return null;
                Assert.Greater(chart.rootVisualElement.Q("selectionChart").worldBound.height, 100);
            }
            finally { if (chart != null) chart.Close(); }
        }

        [UnityTest]
        public IEnumerator Charts_AnalysisMenusSelectorsHistogramTooltipAndRefresh_WorkWithoutEditingAssets()
        {
            var cells = assets.SelectMany(asset => new[] { Cell(asset), new ComponentTableCell(asset, typeof(Cost), "_amount"), Cell(asset, "text") }).ToArray();
            Select(cells);
            var before = assets.Select(asset => EditorJsonUtility.ToJson(asset)).ToArray();
            ComponentTableChartWindow chart = null;
            try
            {
                var contextMenu = new DropdownMenu(); window.BuildCellMenu(contextMenu, cells[0]);
                foreach (var mode in new[] { "Parameter relationship", "Value distribution", "Progression curve" })
                {
                    Assert.IsTrue(SelectionMenu.menu.MenuItems().OfType<DropdownMenuAction>().Any(action => action.name == "Charts/" + mode + "…"));
                    Assert.IsTrue(contextMenu.MenuItems().OfType<DropdownMenuAction>().Any(action => action.name == "Charts/" + mode + "…"));
                }
                SelectionMenu.menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Charts/Parameter relationship…").Execute();
                yield return WaitFor(() => (chart = Resources.FindObjectsOfTypeAll<ComponentTableChartWindow>().SingleOrDefault())?.rootVisualElement.Q("selectionChart")?.worldBound.width > 0);
                Assert.AreEqual(4, chart.Analysis.Count);
                var number = chart.Data.Series.FindIndex(item => item.Name.Contains("Number"));
                var cost = chart.Data.Series.FindIndex(item => item.Name.Contains("Cost"));
                chart.rootVisualElement.Q<PopupField<int>>("chartSeries").value = number;
                chart.rootVisualElement.Q<PopupField<int>>("chartX").value = cost;
                Assert.AreEqual("", chart.Analysis.Message);
                Assert.AreEqual(10, chart.Analysis.Points.Single(point => point.Label == "Row3").Y, "Shared values are readable.");
                chart.rootVisualElement.Q<PopupField<string>>("chartType").value = "Value distribution";
                chart.rootVisualElement.Q<PopupField<int>>("chartBins").value = 10;
                Assert.AreEqual(10, chart.Analysis.Bins.Length); Assert.AreEqual(4, chart.Analysis.Bins.Sum(bin => bin.Rows.Length));
                Assert.AreEqual(2, chart.Analysis.Median);
                chart.CreateGUI(); yield return null; yield return null;
                Assert.AreEqual(10, chart.rootVisualElement.Q<PopupField<int>>("chartBins").value);
                Assert.AreEqual(DisplayStyle.None, chart.rootVisualElement.Q("chartX").resolvedStyle.display);
                var canvas = chart.rootVisualElement.Q("selectionChart");
                var position = canvas.LocalToWorld(new Vector2(76 + (canvas.contentRect.width - 96) / 20, 52));
                using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = position })) canvas.SendEvent(move);
                StringAssert.Contains("Row0", canvas.tooltip); StringAssert.Contains("1 assets", canvas.tooltip);
                chart.rootVisualElement.Q<PopupField<string>>("chartType").value = "Progression curve";
                chart.rootVisualElement.Q<PopupField<int>>("chartGroup").value = 0;
                yield return null; yield return null;
                CollectionAssert.AreEqual(new double[] { 0, 1, 2, 3 }, chart.Analysis.Points.Select(point => point.X));
                Assert.AreEqual(DisplayStyle.None, chart.rootVisualElement.Q("chartBins").resolvedStyle.display);
                Assert.Greater(canvas.worldBound.height, 100);
                var refresh = chart.rootVisualElement.Q<Button>("chartRefresh");
                using (var down = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = refresh.worldBound.center })) refresh.SendEvent(down);
                using (var up = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = refresh.worldBound.center })) refresh.SendEvent(up);
                Assert.AreEqual(number, chart.rootVisualElement.Q<PopupField<int>>("chartSeries").value);
                Assert.AreEqual(cost, chart.rootVisualElement.Q<PopupField<int>>("chartX").value);
                Assert.AreEqual(10, chart.rootVisualElement.Q<PopupField<int>>("chartBins").value);
                CollectionAssert.AreEqual(before, assets.Select(asset => EditorJsonUtility.ToJson(asset)));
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
                assets[0].Components.TryGet(out Cost first); assets[1].Components.TryGet(out Cost second);
                Assert.AreEqual(1, first.Amount); Assert.AreEqual(2, second.Amount);
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                assets[0].Components.TryGet(out first); assets[1].Components.TryGet(out second);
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
            assets[0].Components.TryGet(out MathProbeComponent first); first.number = double.NaN;
            assets[1].Components.TryGet(out MathProbeComponent second); second.number = double.PositiveInfinity;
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

        private static IEnumerator WaitFor(Func<bool> condition)
        {
            var until = EditorApplication.timeSinceStartup + 5;
            while (!condition() && EditorApplication.timeSinceStartup < until) yield return null;
            Assert.IsTrue(condition(), "Timed out waiting for console output.");
        }
    }
}
