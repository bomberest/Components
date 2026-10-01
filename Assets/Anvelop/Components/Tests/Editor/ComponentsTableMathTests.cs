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
    }

    public sealed class ComponentsTableMathTests
    {
        private ComponentsTableWindow window;
        private WeaponAsset[] assets;
        private ComponentsAsset source;
        private string folder;
        private bool hadConsolePreference;
        private bool consolePreference;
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
            if (folder != null) AssetDatabase.DeleteAsset(folder);
            if (hadConsolePreference) EditorPrefs.SetBool(ComponentsTableWindow.ConsolePreferenceKey, consolePreference);
            else EditorPrefs.DeleteKey(ComponentsTableWindow.ConsolePreferenceKey);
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
