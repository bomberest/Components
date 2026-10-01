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
                .OfType<DropdownMenuAction>().Where(action => action.name.StartsWith("Math/")).Select(action => action.name));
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
                .OfType<DropdownMenuAction>().Where(action => action.name.StartsWith("Math/")).Select(action => action.name));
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
