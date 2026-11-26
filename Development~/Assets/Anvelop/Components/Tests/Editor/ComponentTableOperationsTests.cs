using System;
using System.Collections;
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
    public sealed class OperationProbeComponent : IComponent
    {
        public string text;
        public double number;
        public float small;
        public int count;
        public long large;
        [UnityEngine.Range(0, 100)] public double limited;
    }

    public sealed class ComponentTableOperationsTests
    {
        private WeaponAsset[] rows;
        private OperationProbeComponent Probe(int index) { rows[index].ComponentsContainer.TryGet(out OperationProbeComponent value); return value; }
        private ComponentTableCell Cell(int index, string path) => new ComponentTableCell(rows[index], typeof(OperationProbeComponent), path);
        private ComponentsTableContext Context(params ComponentTableCell[] cells) => new ComponentsTableContext(null, typeof(WeaponAsset), "_componentsContainer", rows, rows, rows, cells);
        private ComponentsTableContext Column(string path) => Context(Enumerable.Range(0, rows.Length).Select(index => Cell(index, path)).ToArray());
        private static ComponentTableOperations.Parameters Parameters(ComponentTableOperation operation, double first = 1, double second = 100) =>
            new ComponentTableOperations.Parameters { Operation = operation, FirstNumber = first, SecondNumber = second };

        [SetUp]
        public void SetUp()
        {
            rows = Enumerable.Range(0, 3).Select(index =>
            {
                var row = ScriptableObject.CreateInstance<WeaponAsset>(); row.name = "Config " + index;
                var probe = row.ComponentsContainer.Add<OperationProbeComponent>();
                probe.text = index == 0 ? "  gun_gun  " : index == 1 ? "\tGun_gun\n" : "";
                probe.number = probe.small = probe.count = (index + 1) * 10;
                probe.large = 1000001; probe.limited = (index + 1) * 10;
                return row;
            }).ToArray();
        }

        [TearDown]
        public void TearDown() { foreach (var row in rows) { Undo.ClearUndo(row); Object.DestroyImmediate(row); } }

        [Test]
        public void Text_ReplaceIsLiteralCaseSensitive_TrimAndAffixesPreserveOtherContent_AndUndoIsGrouped()
        {
            var parameters = Parameters(ComponentTableOperation.Replace); parameters.FirstText = "gun"; parameters.SecondText = "sword";
            Assert.IsNull(ComponentTableOperations.BuildPlan(Column("text"), parameters, out var preview));
            Assert.AreEqual("  gun_gun  ", Probe(0).text, "Preview must never write assets.");
            CollectionAssert.AreEqual(new[] { "  sword_sword  ", "\tGun_sword\n", "" }, preview.After);
            Assert.IsNull(ComponentTableOperations.Apply(Column("text"), parameters, out var changed)); Assert.AreEqual(2, changed);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            Assert.AreEqual("  gun_gun  ", Probe(0).text); Assert.AreEqual("\tGun_gun\n", Probe(1).text);
            Undo.PerformRedo(); Assert.AreEqual("  sword_sword  ", Probe(0).text);
            Assert.IsNull(ComponentTableOperations.Apply(Column("text"), Parameters(ComponentTableOperation.Trim), out changed));
            Assert.AreEqual(2, changed); Assert.AreEqual("sword_sword", Probe(0).text); Assert.AreEqual("Gun_sword", Probe(1).text);
            parameters = Parameters(ComponentTableOperation.Affix); parameters.FirstText = "key_"; parameters.SecondText = "_v2";
            Assert.IsNull(ComponentTableOperations.Apply(Column("text"), parameters, out changed)); Assert.AreEqual(3, changed);
            Assert.AreEqual("key__v2", Probe(2).text);
            Probe(0).text = "a.a"; parameters.Operation = ComponentTableOperation.Replace; parameters.FirstText = "."; parameters.SecondText = "";
            Assert.IsNull(ComponentTableOperations.Apply(Context(Cell(0, "text")), parameters, out changed)); Assert.AreEqual("aa", Probe(0).text);
        }

        [TestCase("Multiply", 1.15, 100, 11.5, 23, 34.5)]
        [TestCase("Add", -5, 100, 5, 15, 25)]
        [TestCase("Clamp", 15, 25, 15, 20, 25)]
        public void Numeric_TransformsPreserveDoubles_AndApplyAsOneUndo(string operationName, double first, double second, double a, double b, double c)
        {
            var operation = (ComponentTableOperation)Enum.Parse(typeof(ComponentTableOperation), operationName);
            var parameters = Parameters(operation, first, second);
            Assert.IsNull(ComponentTableOperations.BuildPlan(Column("number"), parameters, out var preview));
            CollectionAssert.AreEqual(new[] { typeof(double), typeof(double), typeof(double) }, preview.After.Select(value => value.GetType()));
            Assert.AreEqual(10, Probe(0).number);
            Assert.IsNull(ComponentTableOperations.Apply(Column("number"), parameters, out _));
            Assert.AreEqual(a, Probe(0).number, 1e-10); Assert.AreEqual(b, Probe(1).number, 1e-10); Assert.AreEqual(c, Probe(2).number, 1e-10);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            CollectionAssert.AreEqual(new[] { 10d, 20, 30 }, Enumerable.Range(0, 3).Select(index => Probe(index).number));
        }

        [Test]
        public void Numeric_RoundingPreservesTypes_AndSupportsDecimalPlacesAndSteps()
        {
            var mixed = Context(Cell(0, "small"), Cell(0, "count"), Cell(0, "large"));
            Assert.IsNull(ComponentTableOperations.BuildPlan(mixed, Parameters(ComponentTableOperation.Multiply, 1.15), out var preview));
            CollectionAssert.AreEqual(new[] { typeof(float), typeof(int), typeof(long) }, preview.After.Select(value => value.GetType()));
            Assert.AreEqual(11.5f, preview.After[0]); Assert.AreEqual(12, preview.After[1]);
            Probe(0).number = -1.25; Probe(1).number = 2.25;
            var parameters = Parameters(ComponentTableOperation.Round); parameters.RoundByStep = false; parameters.DecimalPlaces = 1;
            Assert.IsNull(ComponentTableOperations.BuildPlan(Context(Cell(0, "number"), Cell(1, "number")), parameters, out preview));
            CollectionAssert.AreEqual(new[] { -1.3, 2.3 }, preview.After);
            Probe(0).count = -8; Probe(1).count = 12; Probe(2).count = 28;
            parameters.RoundByStep = true; parameters.FirstNumber = 5;
            Assert.IsNull(ComponentTableOperations.Apply(Column("count"), parameters, out _));
            CollectionAssert.AreEqual(new[] { -10, 10, 30 }, Enumerable.Range(0, 3).Select(index => Probe(index).count));
            Probe(0).number = 1.24; parameters.FirstNumber = 0.5;
            Assert.IsNull(ComponentTableOperations.BuildPlan(Context(Cell(0, "number")), parameters, out preview)); Assert.AreEqual(1d, preview.After[0]);
        }

        [Test]
        public void Normalize_MapsRangesAndPercentages_AndHandlesConstantZeroNegativeAndIntegerInputs()
        {
            var parameters = Parameters(ComponentTableOperation.Normalize);
            Assert.IsNull(ComponentTableOperations.BuildPlan(Column("number"), parameters, out var preview));
            CollectionAssert.AreEqual(new[] { 0d, 0.5, 1 }, preview.After);
            parameters.NormalizeToPercentage = true;
            Assert.IsNull(ComponentTableOperations.BuildPlan(Column("small"), parameters, out preview));
            Assert.AreEqual(100, preview.After.Sum(Convert.ToDouble), 1e-5);
            Assert.IsTrue(preview.After.All(value => value is float));
            foreach (var index in Enumerable.Range(0, 3)) Probe(index).number = 5;
            parameters.NormalizeToPercentage = false;
            Assert.IsNull(ComponentTableOperations.BuildPlan(Column("number"), parameters, out preview)); CollectionAssert.AreEqual(new[] { 0d, 0, 0 }, preview.After);
            foreach (var index in Enumerable.Range(0, 3)) Probe(index).number = 0;
            parameters.NormalizeToPercentage = true;
            Assert.IsNotNull(ComponentTableOperations.BuildPlan(Column("number"), parameters, out _));
            Probe(0).number = -1; Probe(1).number = 3;
            Assert.IsNotNull(ComponentTableOperations.BuildPlan(Column("number"), parameters, out _));
            Assert.IsFalse(ComponentTableOperations.CanApply(Column("count"), ComponentTableOperation.Normalize));
        }

        [Test]
        public void Randomize_UsesSameValuesForPreviewAndApply_StaysInsideBounds_AndDoesNotChangeUnityRandom()
        {
            var context = Context(Cell(0, "count"), Cell(1, "small"), Cell(2, "number"));
            var parameters = Parameters(ComponentTableOperation.Randomize, 2, 5); parameters.Seed = 17;
            var randomState = UnityEngine.Random.state;
            Assert.IsNull(ComponentTableOperations.BuildPlan(context, parameters, out var first));
            Assert.IsNull(ComponentTableOperations.BuildPlan(context, parameters, out var second)); CollectionAssert.AreEqual(first.After, second.After);
            Assert.IsNull(ComponentTableOperations.Apply(context, parameters, out _));
            CollectionAssert.AreEqual(first.After, new object[] { Probe(0).count, Probe(1).small, Probe(2).number });
            Assert.IsTrue(first.After.All(value => Convert.ToDouble(value) >= 2 && Convert.ToDouble(value) <= 5));
            Assert.AreEqual(randomState, UnityEngine.Random.state);
            parameters.FirstNumber = parameters.SecondNumber = 3;
            Assert.IsNull(ComponentTableOperations.BuildPlan(context, parameters, out first)); CollectionAssert.AreEqual(new object[] { 3, 3f, 3d }, first.After);
            parameters.FirstNumber = 2.2; parameters.SecondNumber = 2.8;
            Assert.IsNotNull(ComponentTableOperations.BuildPlan(context, parameters, out _));
        }

        [Test]
        public void Operations_RejectInvalidParametersOverflowConstraintsAndSharedValues_WithoutPartialWrites()
        {
            Assert.IsNotNull(ComponentTableOperations.BuildPlan(Column("text"), Parameters(ComponentTableOperation.Replace), out _));
            Assert.IsNotNull(ComponentTableOperations.BuildPlan(Column("text"), Parameters(ComponentTableOperation.Affix), out _));
            Assert.IsFalse(ComponentTableOperations.CanApply(Context(Cell(0, "text"), Cell(1, "number")), ComponentTableOperation.Trim));
            foreach (var parameters in new[] { Parameters(ComponentTableOperation.Clamp, 10, 0), Parameters(ComponentTableOperation.Round, 0), Parameters(ComponentTableOperation.Multiply, double.NaN) })
                Assert.IsNotNull(ComponentTableOperations.Apply(Column("number"), parameters, out _));
            Probe(0).count = int.MaxValue;
            Assert.IsNotNull(ComponentTableOperations.Apply(Column("count"), Parameters(ComponentTableOperation.Multiply, 2), out _));
            Assert.AreEqual(20, Probe(1).count);
            Probe(0).small = float.MaxValue;
            Assert.IsNotNull(ComponentTableOperations.BuildPlan(Column("small"), Parameters(ComponentTableOperation.Multiply, 2), out _));
            Assert.IsNotNull(ComponentTableOperations.Apply(Context(Cell(0, "number"), Cell(1, "limited")), Parameters(ComponentTableOperation.Multiply, 10), out _));
            Assert.AreEqual(10, Probe(0).number); Assert.AreEqual(20, Probe(1).limited);
            var source = ScriptableObject.CreateInstance<ComponentsAsset>();
            try
            {
                source.Container.Add<OperationProbeComponent>().text = "shared";
                ComponentEditorOperations.FromAsset(new Object[] { rows[1] }, "_componentsContainer", typeof(OperationProbeComponent), source, true, true);
                Assert.IsNotNull(ComponentTableOperations.Apply(Column("text"), Parameters(ComponentTableOperation.Trim), out _));
                Assert.AreEqual("  gun_gun  ", Probe(0).text);
            }
            finally { Object.DestroyImmediate(source); }
        }

        [UnityTest]
        public IEnumerator NumericDialog_HasPaddedAlignedPreview_WithoutScrollingThreeRowsAtDefaultSize()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics.");
            ComponentTableOperationWindow dialog = null;
            try
            {
                foreach (var operation in new[] { ComponentTableOperation.Multiply, ComponentTableOperation.Add, ComponentTableOperation.Clamp,
                    ComponentTableOperation.Round, ComponentTableOperation.Normalize, ComponentTableOperation.Randomize })
                foreach (var path in operation == ComponentTableOperation.Normalize ? new[] { "number" } : new[] { "number", "count" })
                {
                    dialog = ComponentTableOperationWindow.Open(Column(path), operation);
                    yield return null; yield return null;
                    var root = dialog.rootVisualElement;
                    if (operation == ComponentTableOperation.Multiply)
                    {
                        root.Q<DoubleField>("operationFactor").value = 1.15;
                        yield return WaitFor(() => root.Q<Button>("operationApply").enabledSelf);
                    }
                    yield return WaitFor(() => root.Q("operationPreviews").childCount == 3
                        && root.Q("operationPreviews").Children().Last().worldBound.height > 0);
                    var body = root.Q<ScrollView>("operationBody");
                    var preview = root.Q("operationPreviews");
                    var examples = preview.Children().ToArray();
                    Assert.GreaterOrEqual(root.Q("operationParameters").worldBound.xMin - body.contentViewport.worldBound.xMin, 12,
                        "ScrollView's content container must retain the intended padding.");
                    Assert.LessOrEqual(examples.Last().worldBound.yMax, body.contentViewport.worldBound.yMax + 1,
                        operation + " (" + path + "): three examples must fit without scrolling.");
                    Assert.LessOrEqual(body.verticalScroller.highValue, 1, operation + " (" + path + ")");
                    Assert.IsFalse(preview.Query<TextField>().ToList().Any(), "Preview values should not look like editable fields.");
                    var firstValues = examples[0].Query<Label>(className: "acmp-operation-value").ToList();
                    var headings = root.Query<Label>(className: "acmp-operation-value").ToList().Take(2).ToArray();
                    Assert.AreEqual(headings[0].worldBound.xMin, firstValues[0].worldBound.xMin, 1);
                    Assert.AreEqual(headings[1].worldBound.xMin, firstValues[1].worldBound.xMin, 1);
                    Assert.AreEqual(firstValues[0].worldBound.center.y, firstValues[1].worldBound.center.y, 1);
                    var apply = root.Q<Button>("operationApply");
                    var cancel = root.Query<Button>().ToList().Single(button => button.text == "Cancel");
                    Assert.AreEqual(26, apply.worldBound.height, 1);
                    Assert.AreEqual(cancel.worldBound.center.y, apply.worldBound.center.y, 1);
                    dialog.Close(); dialog = null;
                }
            }
            finally { if (dialog != null) dialog.Close(); }
        }

        [UnityTest]
        public IEnumerator EveryParameterizedOperation_AppliesThroughItsControls_AndCanBeUndone()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics.");
            ComponentTableOperationWindow dialog = null;
            try
            {
                foreach (var operation in new[] { ComponentTableOperation.Multiply, ComponentTableOperation.Add, ComponentTableOperation.Clamp,
                    ComponentTableOperation.Round, ComponentTableOperation.Normalize, ComponentTableOperation.Randomize })
                {
                    dialog = ComponentTableOperationWindow.Open(Column("number"), operation);
                    yield return null; yield return null;
                    var root = dialog.rootVisualElement;
                    switch (operation)
                    {
                        case ComponentTableOperation.Multiply: root.Q<DoubleField>("operationFactor").value = 2; break;
                        case ComponentTableOperation.Add: root.Q<DoubleField>("operationAmount").value = -1; break;
                        case ComponentTableOperation.Clamp: root.Q<DoubleField>("operationMinimum").value = 15; root.Q<DoubleField>("operationMaximum").value = 25; break;
                        case ComponentTableOperation.Round: root.Q<DoubleField>("operationStep").value = 25; break;
                        case ComponentTableOperation.Normalize: root.Q<PopupField<string>>("operationNormalizeMode").value = "Sum 100%"; break;
                        case ComponentTableOperation.Randomize: root.Q<DoubleField>("operationMinimum").value = 2; root.Q<DoubleField>("operationMaximum").value = 5; break;
                    }
                    yield return WaitFor(() => root.Q<Button>("operationApply").enabledSelf);
                    Click(root.Q<Button>("operationApply")); dialog = null;
                    Assert.IsTrue(Enumerable.Range(0, 3).Any(index => Probe(index).number != (index + 1) * 10));
                    Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                    CollectionAssert.AreEqual(new[] { 10d, 20, 30 }, Enumerable.Range(0, 3).Select(index => Probe(index).number));
                }
                dialog = ComponentTableOperationWindow.Open(Column("text"), ComponentTableOperation.Affix);
                yield return null; yield return null;
                dialog.rootVisualElement.Q<TextField>("operationPrefix").value = "key_";
                dialog.rootVisualElement.Q<TextField>("operationSuffix").value = "_v2";
                yield return WaitFor(() => dialog.rootVisualElement.Q<Button>("operationApply").enabledSelf);
                Click(dialog.rootVisualElement.Q<Button>("operationApply")); dialog = null;
                Assert.AreEqual("key__v2", Probe(2).text);
            }
            finally { if (dialog != null) dialog.Close(); }
        }

        [UnityTest]
        public IEnumerator Dialogs_KeepCapturedSelection_ShowPreview_InheritThemes_AndCancelWithoutChanges()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics.");
            var window = ScriptableObject.CreateInstance<ComponentsTableWindow>();
            ComponentTableOperationWindow dialog = null;
            var theme = ComponentsTableThemes.Current.Id;
            var hadConsole = EditorPrefs.HasKey(ComponentsTableWindow.ConsolePreferenceKey); var console = EditorPrefs.GetBool(ComponentsTableWindow.ConsolePreferenceKey);
            try
            {
                using (var serialized = new SerializedObject(window)) { serialized.FindProperty("_containerPath").stringValue = "_componentsContainer"; serialized.ApplyModifiedPropertiesWithoutUndo(); }
                window.ShowUtility(); window.CreateGUI();
                var selected = typeof(ComponentsTableWindow).GetField("_selectedCells", BindingFlags.Instance | BindingFlags.NonPublic);
                selected.SetValue(window, Enumerable.Range(0, 3).Select(index => Cell(index, "text")).ToList());
                var menu = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Selection").menu;
                menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Text/Replace…").Execute();
                dialog = Resources.FindObjectsOfTypeAll<ComponentTableOperationWindow>().Single();
                yield return null; yield return null;
                var root = dialog.rootVisualElement;
                root.Q<TextField>("operationFind").value = "gun"; root.Q<TextField>("operationReplacement").value = "sword";
                yield return WaitFor(() => root.Q<Button>("operationApply").enabledSelf);
                Assert.AreEqual("  gun_gun  ", Probe(0).text);
                Assert.AreEqual(3, root.Q("operationPreviews").childCount);
                selected.SetValue(window, new[] { Cell(0, "number") }.ToList());
                Click(root.Q<Button>("operationApply")); dialog = null;
                Assert.AreEqual("  sword_sword  ", Probe(0).text); Assert.AreEqual(10, Probe(0).number);
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); Assert.AreEqual("  gun_gun  ", Probe(0).text);
                var captured = new ComponentsTableContext(window, typeof(WeaponAsset), "_componentsContainer", rows, rows, rows, Enumerable.Range(0, 3).Select(index => Cell(index, "number")));
                foreach (var choice in ComponentsTableThemes.Choices)
                {
                    ComponentsTableThemes.Set(choice.Id);
                    dialog = ComponentTableOperationWindow.Open(captured, ComponentTableOperation.Clamp);
                    dialog.position = new Rect(100, 100, 460, 320);
                    yield return null; yield return null;
                    root = dialog.rootVisualElement;
                    Assert.IsTrue(root.ClassListContains(choice.ClassName));
                    Assert.LessOrEqual(root.Q<Button>("operationApply").worldBound.xMax, root.worldBound.xMax + 1);
                    Assert.LessOrEqual(root.Q<Button>("operationApply").worldBound.yMax, root.worldBound.yMax + 1);
                    Assert.AreEqual(3, root.Q("operationPreviews").childCount);
                    root.Q<DoubleField>("operationMinimum").value = 20;
                    yield return WaitFor(() => root.Q<Button>("operationApply").enabledSelf);
                    yield return WaitFor(() => root.Query<Label>(className: "acmp-operation-value-changed").ToList().Any(label => label.worldBound.height > 0));
                    Assert.IsTrue(root.customStyle.TryGetValue(new CustomStyleProperty<Color>("--acmp-accent"), out var accent));
                    Assert.AreEqual(accent, root.Query<Label>(className: "acmp-operation-value-changed").First().resolvedStyle.color,
                        "The theme must preserve the accent on changed preview values.");
                    Click(root.Query<Button>().ToList().Single(button => button.text == "Cancel")); dialog = null;
                    Assert.AreEqual(10, Probe(0).number);
                    dialog = ComponentTableOperationWindow.Open(captured, ComponentTableOperation.Round);
                    yield return null; yield return null;
                    root = dialog.rootVisualElement;
                    var modeText = root.Q<PopupField<string>>("operationRoundMode").Q(className: PopupField<string>.textUssClassName);
                    Assert.IsTrue(root.customStyle.TryGetValue(new CustomStyleProperty<Color>("--acmp-list-text"), out var foreground));
                    Assert.AreEqual(foreground, modeText.resolvedStyle.color, "Popup text must stay readable in every theme.");
                    root.Q<DoubleField>("operationStep").value = 0;
                    yield return WaitFor(() => root.Q<Label>("operationError").text.Length > 0);
                    Assert.IsTrue(root.customStyle.TryGetValue(new CustomStyleProperty<Color>("--acmp-warn"), out var warning));
                    Assert.AreEqual(warning, root.Q<Label>("operationError").resolvedStyle.color);
                    Assert.IsFalse(root.Q<Button>("operationApply").enabledSelf);
                    dialog.Close(); dialog = null;
                }
                var cellMenu = new DropdownMenu(); window.BuildCellMenu(cellMenu, Cell(0, "number"));
                foreach (var name in new[] { "Multiply…", "Add or subtract…", "Clamp…", "Round…", "Normalize…", "Randomize…" })
                    Assert.IsTrue(cellMenu.MenuItems().OfType<DropdownMenuAction>().Any(action => action.name == "Math/" + name));
            }
            finally
            {
                if (dialog != null) dialog.Close(); window.Close(); ComponentsTableThemes.Set(theme);
                if (hadConsole) EditorPrefs.SetBool(ComponentsTableWindow.ConsolePreferenceKey, console); else EditorPrefs.DeleteKey(ComponentsTableWindow.ConsolePreferenceKey);
            }
        }

        private static void Click(Button button)
        {
            using (var evt = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
            using (var evt = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
        }

        private static IEnumerator WaitFor(Func<bool> condition)
        {
            var until = EditorApplication.timeSinceStartup + 5;
            while (!condition() && EditorApplication.timeSinceStartup < until) yield return null;
            Assert.IsTrue(condition(), "Timed out waiting for operation preview.");
        }
    }
}
