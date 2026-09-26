using System;
using System.Collections;
using System.Linq;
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
    public sealed class TableCellValues : IComponent
    {
        public int amount;
        public string text;
        public bool enabled;
        public float weight;
        [UnityEngine.Range(1, 5)] public int limited = 2;
    }

    public sealed class ComponentTableCellTests
    {
        private string folder;
        private WeaponAsset[] assets;
        private ComponentsTableWindow window;
        private MultiColumnListView Table => window.rootVisualElement.Q<MultiColumnListView>();
        private ScrollView Details => window.rootVisualElement.Q<ScrollView>("selectionEditor");

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            folder = "Assets/CellTest_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring(7));
            assets = Enumerable.Range(0, 4).Select(i =>
            {
                var asset = ScriptableObject.CreateInstance<WeaponAsset>();
                asset.Components.Add<Cost>().Amount = i + 10;
                asset.Components.Add<TitleLocalization>().Key = "key_" + i;
                var values = asset.Components.Add<TableCellValues>(); values.amount = 100 + i; values.text = "text_" + i;
                AssetDatabase.CreateAsset(asset, folder + "/Row" + i + ".asset");
                return asset;
            }).ToArray();
            ComponentsTableWindow.OpenFor(new Object[] { assets[0] }, "_components");
            window = EditorWindow.GetWindow<ComponentsTableWindow>();
            window.position = new Rect(80, 80, 1300, 700);
            window.rootVisualElement.Q<ToolbarSearchField>("assetFilter").value = folder;
            window.rootVisualElement.Q<Toggle>("selectCellsMode").value = true;
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null) window.Close();
            AssetDatabase.DeleteAsset(folder);
        }

        [UnityTest]
        public IEnumerator ArbitraryIntegerCells_ApplyOnlySelectedFieldsAndUndoAsOneAction()
        {
            Columns(typeof(Cost).FullName + ":_amount", typeof(TableCellValues).FullName + ":amount");
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Pick(assets[0], typeof(Cost), "_amount");
            Pick(assets[2], typeof(Cost), "_amount", EventModifiers.Control);
            Pick(assets[0], typeof(TableCellValues), "amount", EventModifiers.Command);
            yield return WaitFor(() => Details.Q<IntegerField>() != null);
            Assert.AreEqual(3, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            yield return TypeValue(Details.Q<IntegerField>(), "44");
            Click(Details.Q<Button>("applyCellValue"));
            yield return WaitFor(() => Cost(0) == 44 && Cost(2) == 44 && Values(0).amount == 44);
            Assert.AreEqual(11, Cost(1)); Assert.AreEqual(102, Values(2).amount);
            Assert.AreEqual("key_0", assets[0].Components.Components.OfType<TitleLocalization>().Single().Key);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            yield return WaitFor(() => Cost(0) == 10 && Cost(2) == 12 && Values(0).amount == 100);
            Undo.PerformRedo();
            yield return WaitFor(() => Cost(0) == 44 && Values(0).amount == 44);
        }

        [UnityTest]
        public IEnumerator StringsAcrossColumnsAndIncompatibleSelection_AreHandledExplicitly()
        {
            Columns(typeof(TitleLocalization).FullName + ":_key", typeof(TableCellValues).FullName + ":text", typeof(Cost).FullName + ":_amount");
            var titleColumn = Table.columns.First(column => column.name.StartsWith(typeof(TitleLocalization).FullName + ":"));
            titleColumn.visible = true;
            var titlePath = titleColumn.name.Substring((typeof(TitleLocalization).FullName + ":").Length);
            yield return Ready(assets[0], typeof(TitleLocalization), titlePath);
            Pick(assets[0], typeof(TitleLocalization), titlePath);
            Assert.AreEqual(1, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count, "First string cell should be selected.");
            Pick(assets[1], typeof(TableCellValues), "text", EventModifiers.Control);
            Assert.AreEqual(2, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count, "Both string cells should remain selected.");
            yield return WaitFor(() => Details.Q<TextField>() != null);
            yield return TypeText(Details.Q<TextField>(), "shared_text");
            Click(Details.Q<Button>("applyCellValue"));
            yield return WaitFor(() => Values(1).text == "shared_text");
            Assert.AreEqual("shared_text", assets[0].Components.Components.OfType<TitleLocalization>().Single().Key);
            Assert.AreEqual("text_0", Values(0).text);
            Pick(assets[2], typeof(Cost), "_amount", EventModifiers.Control);
            Assert.IsNull(Details.Q<Button>("applyCellValue"));
            StringAssert.Contains("same type", Details.Q<HelpBox>().text);
            Assert.AreEqual(12, Cost(2));
        }

        [UnityTest]
        public IEnumerator RangeColumnAndFiltering_PreserveOnlyVisibleCellSelection()
        {
            Columns(typeof(Cost).FullName + ":_amount");
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Pick(assets[0], typeof(Cost), "_amount");
            Pick(assets[3], typeof(Cost), "_amount", EventModifiers.Shift);
            Assert.AreEqual(4, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            Pick(assets[1], typeof(Cost), "_amount", EventModifiers.Control);
            Assert.AreEqual(3, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            Click(window.rootVisualElement.Q<Button>("selectCellColumn"));
            Assert.AreEqual(4, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            window.rootVisualElement.Q<ToolbarSearchField>("assetFilter").value = folder + " Row2";
            yield return WaitFor(() => Table.itemsSource.Count == 1 && Details.Q<IntegerField>() != null);
            yield return TypeValue(Details.Q<IntegerField>(), "61");
            Click(Details.Q<Button>("applyCellValue"));
            yield return WaitFor(() => Cost(2) == 61);
            Assert.AreEqual(10, Cost(0)); Assert.AreEqual(11, Cost(1)); Assert.AreEqual(13, Cost(3));
            window.CreateGUI();
            yield return WaitFor(() => Details.Q<Button>("applyCellValue") != null);
            Assert.IsTrue(window.rootVisualElement.Q<Toggle>("selectCellsMode").value);
            yield return WaitFor(() => window.rootVisualElement.Q<Button>("clearCells").worldBound.width > 0);
            Click(window.rootVisualElement.Q<Button>("clearCells"));
            Assert.IsNull(Details.Q<Button>("applyCellValue"));
            window.Close(); window = null;
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<ComponentEditBuffer>());
        }

        [UnityTest]
        public IEnumerator SharedCells_CannotBeSelectedOrWrittenThrough()
        {
            var source = ScriptableObject.CreateInstance<ComponentsAsset>(); source.Container.Add<Cost>().Amount = 90;
            AssetDatabase.CreateAsset(source, folder + "/Shared.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[1] }, "_components", typeof(Cost), source, true, true);
            window.Refresh(true); Columns(typeof(Cost).FullName + ":_amount");
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Pick(assets[0], typeof(Cost), "_amount");
            Pick(assets[1], typeof(Cost), "_amount", EventModifiers.Control);
            Assert.AreEqual(1, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            Click(window.rootVisualElement.Q<Button>("selectCellColumn"));
            Assert.AreEqual(3, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            yield return WaitFor(() => Details.Q<IntegerField>() != null);
            yield return TypeValue(Details.Q<IntegerField>(), "29");
            Click(Details.Q<Button>("applyCellValue"));
            yield return WaitFor(() => Cost(0) == 29 && Cost(2) == 29 && Cost(3) == 29);
            Assert.AreEqual(90, Cost(1));
            Assert.AreEqual(90, ((Cost)source.Container.FindLocal(typeof(Cost))).Amount);
        }

        [Test]
        public void Apply_PreflightsConstraintsAndStaleLinksBeforeAnyWrites()
        {
            var a = new ComponentTableCell(assets[0], typeof(TableCellValues), "amount");
            var b = new ComponentTableCell(assets[1], typeof(TableCellValues), "limited");
            var buffer = ScriptableObject.CreateInstance<ComponentEditBuffer>();
            buffer.value = new TableCellValues { amount = 8 };
            try
            {
                using (var serialized = new SerializedObject(buffer))
                {
                    var value = serialized.FindProperty("value.amount");
                    Assert.IsNotNull(ComponentTableCells.Apply(new[] { a, b }, "_components", a, value));
                    Assert.AreEqual(100, Values(0).amount); Assert.AreEqual(2, Values(1).limited);
                    value.intValue = 4;
                    Assert.IsNull(ComponentTableCells.Apply(new[] { a, b }, "_components", a, value));
                    Assert.AreEqual(4, Values(0).amount); Assert.AreEqual(4, Values(1).limited);
                    assets[1].Components.Remove<TableCellValues>();
                    value.intValue = 3;
                    Assert.IsNotNull(ComponentTableCells.Apply(new[] { a, b }, "_components", a, value));
                    Assert.AreEqual(4, Values(0).amount);
                }
            }
            finally { buffer.value = null; Object.DestroyImmediate(buffer); }
        }

        private int Cost(int index) { assets[index].Components.TryGet(out Cost cost); return cost.Amount; }
        private TableCellValues Values(int index) { assets[index].Components.TryGet(out TableCellValues values); return values; }
        private VisualElement Cell(Object owner, Type type, string path) => Table.Q<VisualElement>("cell:" + owner.GetInstanceID() + ":" + type.FullName + ":" + path);
        private void Columns(params string[] names) { foreach (var column in Table.columns) column.visible = column.name == "asset" || names.Contains(column.name); }
        private IEnumerator Ready(Object owner, Type type, string path) => WaitFor(() => Cell(owner, type, path)?.worldBound.width > 0);
        private void Pick(Object owner, Type type, string path, EventModifiers modifiers = EventModifiers.None)
        {
            var cell = Cell(owner, type, path); Assert.IsNotNull(cell);
            using (var evt = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = cell.worldBound.center, modifiers = modifiers })) cell.SendEvent(evt);
            using (var evt = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = cell.worldBound.center, modifiers = modifiers })) cell.SendEvent(evt);
        }
        private static IEnumerator TypeValue(IntegerField field, string text)
        {
            field.isDelayed = true; field.Focus(); field.SelectAll(); yield return null;
            foreach (var ch in text) Key(field.Q("unity-text-input"), (KeyCode)((int)KeyCode.Alpha0 + ch - '0'), ch);
            Key(field.Q("unity-text-input"), KeyCode.Return, '\n'); yield return null;
        }
        private static IEnumerator TypeText(TextField field, string text)
        {
            field.isDelayed = true; field.Focus(); field.SelectAll(); yield return null;
            foreach (var ch in text) Key(field.Q("unity-text-input"), KeyCode.None, ch);
            Key(field.Q("unity-text-input"), KeyCode.Return, '\n'); yield return null;
        }
        private static void Key(VisualElement input, KeyCode code, char ch)
        {
            using (var evt = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = code, character = ch })) input.SendEvent(evt);
            using (var evt = KeyUpEvent.GetPooled(new Event { type = EventType.KeyUp, keyCode = code, character = ch })) input.SendEvent(evt);
        }
        private static void Click(Button button)
        {
            Assert.IsNotNull(button);
            using (var evt = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
            using (var evt = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
        }
        private static IEnumerator WaitFor(Func<bool> condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            var deadline = EditorApplication.timeSinceStartup + 5;
            while (!condition() && EditorApplication.timeSinceStartup < deadline) yield return null;
            Assert.IsTrue(condition(), "Cell UI state at line " + line);
        }
    }
}
