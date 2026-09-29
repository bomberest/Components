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
    public sealed class ComponentsTableTests
    {
        private string folder;
        private WeaponAsset[] assets;
        private ComponentsTableWindow window;
        private MultiColumnListView Table => window.rootVisualElement.Q<MultiColumnListView>();
        private ScrollView Details => window.rootVisualElement.Q<ScrollView>("selectionEditor");
        private ToolbarSearchField Filter => window.rootVisualElement.Q<ToolbarSearchField>("assetFilter");

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            var name = "TableTest_" + Guid.NewGuid().ToString("N");
            folder = "Assets/" + name;
            AssetDatabase.CreateFolder("Assets", name);
            assets = Enumerable.Range(0, 6).Select(i =>
            {
                var asset = ScriptableObject.CreateInstance<WeaponAsset>();
                asset.Components.Add<Cost>().Amount = i;
                asset.Components.Add<TitleLocalization>().Key = "title_" + i;
                AssetDatabase.CreateAsset(asset, folder + (i < 3 ? "/GroupA" : "/GroupB") + i + ".asset");
                return asset;
            }).ToArray();
            ComponentsTableWindow.OpenFor(new Object[] { assets[0], assets[2] }, "_components");
            window = EditorWindow.GetWindow<ComponentsTableWindow>();
            window.position = new Rect(80, 80, 1200, 700);
            Filter.value = folder;
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null) window.Close();
            if (folder != null) AssetDatabase.DeleteAsset(folder);
        }

        [UnityTest]
        public IEnumerator TableButton_TransfersSelectionAndIncludesSubAssetsOnlyOfTargetType()
        {
            var sub = ScriptableObject.CreateInstance<WeaponAsset>(); sub.name = "Sub weapon";
            sub.Components.Add<Cost>().Amount = 12;
            AssetDatabase.AddObjectToAsset(sub, assets[0]);
            var other = ScriptableObject.CreateInstance<ComponentsAsset>();
            AssetDatabase.CreateAsset(other, folder + "/Other.asset");
            var inspector = ScriptableObject.CreateInstance<RequirementsDrawerTestWindow>();
            using (var serialized = new SerializedObject(new Object[] { assets[1], assets[4] }))
                try
                {
                    var property = serialized.FindProperty("_components"); property.isExpanded = true;
                    inspector.rootVisualElement.Add(new ComponentsDrawer().CreatePropertyGUI(property));
                    inspector.ShowUtility();
                    var button = inspector.rootVisualElement.Q<Button>("openTable");
                    yield return WaitFor(() => button?.worldBound.width > 0);
                    Click(button);
                    Filter.value = folder;
                    yield return WaitFor(() => Table.itemsSource.Count == 7);
                    CollectionAssert.AreEquivalent(new[] { assets[1], assets[4] }, Table.selectedItems);
                    Assert.IsTrue(Table.itemsSource.Cast<Object>().Contains(sub));
                    Assert.IsFalse(Table.itemsSource.Cast<Object>().Contains(other));
                    Assert.AreEqual(3, Table.columns.Count);
                }
                finally { inspector.Close(); }
        }

        [UnityTest]
        public IEnumerator CellKeyboardEdit_ChangesOnlyOneAssetAndUndoPreservesOtherValues()
        {
            IntegerField field = null;
            yield return WaitFor(() => CostCell(assets[0])?.worldBound.width > 0);
            BeginEdit(CostCell(assets[0]));
            yield return null; yield return null;
            yield return WaitFor(() => CostCell(assets[0])?.Q<IntegerField>()?.worldBound.width > 0);
            field = CostCell(assets[0]).Q<IntegerField>();
            Assert.IsTrue(field.enabledInHierarchy);
            yield return Enter(field, "42");
            yield return WaitFor(() => Amount(assets[0]) == 42);
            Assert.AreEqual(2, Amount(assets[2]), "Cell edits must not silently overwrite the other selected row.");
            Assert.AreEqual("title_0", assets[0].Components.Components.OfType<TitleLocalization>().Single().Key);
            var before = field;
            window.Refresh(false);
            Assert.AreSame(before, CostCell(assets[0]).Q<IntegerField>(), "Value refresh must preserve focused input fields.");
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            yield return WaitFor(() => Amount(assets[0]) == 0 && CostCell(assets[0])?.Q<IntegerField>()?.value == 0);
            Undo.PerformRedo();
            yield return WaitFor(() => Amount(assets[0]) == 42);
        }

        [UnityTest]
        public IEnumerator BulkKeyboardEdit_RespectsFilteredSelectionAndSelectionControls()
        {
            Filter.value = folder + " GroupA";
            yield return WaitFor(() => Table.itemsSource.Count == 3);
            SelectMenu("All assets");
            Click(window.rootVisualElement.Q<Button>("showInspector"));
            Assert.AreEqual(3, Table.selectedIndices.Count());
            VisualElement cost = null;
            yield return WaitFor(() => (cost = Details.Query<VisualElement>(className: "acmp-row").ToList().FirstOrDefault(row => row.userData as Type == typeof(Cost))) != null);
            cost.Q<Foldout>().value = true;
            IntegerField amount = null;
            yield return WaitFor(() => (amount = cost.Q<IntegerField>()) != null);
            Assert.IsTrue(amount.showMixedValue);
            yield return Enter(amount, "73");
            yield return WaitFor(() => assets.Take(3).All(asset => Amount(asset) == 73));
            CollectionAssert.AreEqual(new[] { 3, 4, 5 }, assets.Skip(3).Select(Amount));
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            yield return WaitFor(() => assets.Take(3).Select(Amount).SequenceEqual(new[] { 0, 1, 2 }));
            Table.SetSelection(new[] { 0 });
            SelectMenu("Invert assets");
            CollectionAssert.AreEqual(new[] { 1, 2 }, Table.selectedIndices);
            Filter.value = folder;
            Assert.AreEqual(2, Table.selectedIndices.Count());
            SelectMenu("No assets");
            window.Refresh(true); window.CreateGUI();
            Assert.IsEmpty(Table.selectedIndices);
            Assert.AreEqual(folder, Filter.value);
        }

        [UnityTest]
        public IEnumerator SharedValues_AreReadOnlyAndUpdateFromSource()
        {
            var source = ScriptableObject.CreateInstance<ComponentsAsset>();
            source.Container.Add<Cost>().Amount = 81;
            AssetDatabase.CreateAsset(source, folder + "/Shared.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[0] }, "_components", typeof(Cost), source, true, true);
            window.Refresh(true);
            yield return WaitFor(() => CostCell(assets[0])?.Q<IntegerField>()?.value == 81);
            Assert.IsFalse(CostCell(assets[0]).Q<IntegerField>().enabledInHierarchy);
            StringAssert.Contains("Read only", CostCell(assets[0]).tooltip);
            using (var serialized = new SerializedObject(source))
            {
                ComponentEditorOperations.Find(serialized.FindProperty("_components"), typeof(Cost)).FindPropertyRelative("_amount").intValue = 91;
                serialized.ApplyModifiedProperties();
            }
            yield return WaitFor(() => CostCell(assets[0])?.Q<IntegerField>()?.value == 91);
            source.Container.Remove<Cost>(); EditorUtility.SetDirty(source);
            window.Refresh(false);
            yield return WaitFor(() => CostCell(assets[0])?.Q<Button>()?.text == "Broken reference…");
            Assert.AreEqual(2, Amount(assets[2]));
        }

        [UnityTest]
        public IEnumerator ComplexFields_OpenSelectionEditorAndDisposeBuffersOnClose()
        {
            foreach (var asset in assets.Take(2))
            {
                asset.Components.Add<MultiEditTestComponent>().numbers = new System.Collections.Generic.List<int> { 1, 2 };
                EditorUtility.SetDirty(asset);
            }
            window.Refresh(false);
            Table.SetSelection(new[] { 0, 1 });
            var key = "cell:" + assets[0].GetInstanceID() + ":" + typeof(MultiEditTestComponent).FullName + ":numbers";
            VisualElement cell = null;
            // Native column visibility controls can focus the complex field without horizontal scrolling in this test.
            foreach (var column in Table.columns) column.visible = column.name == "asset" || column.name.EndsWith(":numbers");
            yield return WaitFor(() => (cell = Table.Q<VisualElement>(key))?.Q<Button>()?.worldBound.width > 0);
            Click(cell.Q<Button>());
            yield return WaitFor(() => Details.Query<VisualElement>(className: "acmp-row").ToList()
                .FirstOrDefault(row => row.userData as Type == typeof(MultiEditTestComponent))?.Q<Foldout>()?.value == true);
            Assert.AreEqual(2, Table.selectedIndices.Count());
            window.Close(); window = null;
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<ComponentEditBuffer>(), "Closing the table must dispose cell and selection edit buffers.");
        }

        [UnityTest]
        public IEnumerator OneHundredAssets_EditTogetherAndRecycledCellsKeepTheirOwner()
        {
            var many = assets.ToList();
            for (var i = many.Count; i < 100; i++)
            {
                var asset = ScriptableObject.CreateInstance<WeaponAsset>();
                asset.Components.Add<Cost>().Amount = i;
                asset.Components.Add<TitleLocalization>().Key = "title_" + i;
                AssetDatabase.CreateAsset(asset, folder + "/Batch" + i.ToString("D3") + ".asset");
                many.Add(asset);
            }
            window.Refresh(true);
            yield return WaitFor(() => Table.itemsSource.Count == 100);
            SelectMenu("All assets");
            Click(window.rootVisualElement.Q<Button>("showInspector"));
            VisualElement row = null;
            yield return WaitFor(() => (row = Details.Query<VisualElement>(className: "acmp-row").ToList()
                .FirstOrDefault(element => element.userData as Type == typeof(Cost))) != null);
            row.Q<Foldout>().value = true;
            yield return WaitFor(() => row.Q<IntegerField>()?.worldBound.width > 0);
            yield return Enter(row.Q<IntegerField>(), "18");
            yield return WaitFor(() => many.All(asset => Amount(asset) == 18));
            Assert.Less(Table.Query<VisualElement>(className: "acmp-table-cell").ToList().Count, 100, "Only visible rows should allocate cells.");
            var last = (WeaponAsset)Table.itemsSource[99];
            Table.ScrollToItem(99);
            yield return WaitFor(() => CostCell(last)?.worldBound.width > 0);
            BeginEdit(CostCell(last));
            yield return null; yield return null;
            yield return WaitFor(() => CostCell(last)?.Q<IntegerField>()?.worldBound.width > 0);
            yield return Enter(CostCell(last).Q<IntegerField>(), "46");
            yield return WaitFor(() => Amount(last) == 46);
            Assert.IsTrue(many.Where(asset => asset != last).All(asset => Amount(asset) == 18));
        }

        [UnityTest]
        public IEnumerator AssetNameDoubleClick_OpensInspectorForThatAssetAlone()
        {
            SelectMenu("All assets");
            Assert.AreEqual(6, Table.selectedIndices.Count());
            yield return WaitFor(() => AssetName(assets[3])?.worldBound.width > 0);
            DoubleClick(AssetName(assets[3]));
            CollectionAssert.AreEqual(new[] { assets[3] }, Table.selectedItems,
                "Double-clicking an asset name must leave only that asset selected.");
            var toggle = window.rootVisualElement.Q<Button>("showInspector");
            Assert.IsTrue(toggle.ClassListContains("acmp-inspector-open"), "The Inspector pane must open.");
            IntegerField amount = null;
            yield return WaitFor(() =>
            {
                var row = Details.Query<VisualElement>(className: "acmp-row").ToList()
                    .FirstOrDefault(element => element.userData as Type == typeof(Cost));
                if (row?.Q<Foldout>() is Foldout foldout) foldout.value = true;
                return (amount = row?.Q<IntegerField>()) != null;
            });
            yield return WaitFor(() => amount.value == 3);
            Assert.IsFalse(amount.showMixedValue, "The Inspector must show the double-clicked asset only, not the previous group.");
            var scroll = Table.Q<ScrollView>();
            scroll.horizontalScroller.value = 450;
            var pinned = window.rootVisualElement.Q("pinnedAssetNames");
            yield return WaitFor(() => !pinned.ClassListContains("acmp-hidden"));
            yield return null; yield return null;
            var pinnedName = pinned.Query<Label>().ToList().First(label => label.text == assets[1].name);
            DoubleClick(pinnedName);
            CollectionAssert.AreEqual(new[] { assets[1] }, Table.selectedItems,
                "Pinned asset names must forward the double-click to the table row.");
        }

        [UnityTest]
        public IEnumerator ComponentChangeOnOneRow_KeepsOtherRowsBoundAndShowsTheNewField()
        {
            IntegerField untouched = null;
            yield return WaitFor(() => (untouched = CostCell(assets[1])?.Q<IntegerField>())?.worldBound.width > 0);
            Assert.IsNotNull(CostCell(assets[0])?.Q<IntegerField>(), "Every row shares the Cost column.");
            // Add and remove a component on a single row: the column set never changes,
            // so the grid must update in place instead of rebuilding every cell.
            ComponentEditorOperations.Remove(new Object[] { assets[0] }, "_components", typeof(Cost));
            window.Refresh(false);
            yield return WaitFor(() => CostCell(assets[0])?.Q<IntegerField>() == null);
            ComponentEditorOperations.Add(new Object[] { assets[0] }, "_components", typeof(Cost));
            window.Refresh(false);
            Assert.IsNotNull(CostCell(assets[0])?.Q<IntegerField>(), "The changed row must show the added component without a column rebuild.");
            Assert.AreSame(untouched, CostCell(assets[1])?.Q<IntegerField>(),
                "Component changes on one row must not recreate the cells of untouched rows.");
        }

        private Label AssetName(Object asset) => Table.Query<Label>(className: "acmp-table-asset-name").ToList()
            .FirstOrDefault(label => ReferenceEquals(label.userData, asset));

        private static void DoubleClick(VisualElement element)
        {
            using (var evt = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, clickCount = 2, mousePosition = element.worldBound.center })) element.SendEvent(evt);
            using (var evt = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = element.worldBound.center })) element.SendEvent(evt);
        }

        private static void BeginEdit(VisualElement cell)
        {
            using (var evt = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, clickCount = 2, mousePosition = cell.worldBound.center })) cell.SendEvent(evt);
            using (var evt = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = cell.worldBound.center })) cell.SendEvent(evt);
        }

        private VisualElement CostCell(Object asset) => Table.Q<VisualElement>("cell:" + asset.GetInstanceID() + ":" + typeof(Cost).FullName + ":_amount");
        private static int Amount(WeaponAsset asset) { asset.Components.TryGet(out Cost cost); return cost.Amount; }
        private static IEnumerator Enter(IntegerField field, string text)
        {
            field.isDelayed = true;
            var input = field.Q("unity-text-input");
            Assert.IsNotNull(input);
            input.Q<TextElement>()?.Focus(); field.SelectAll();
            yield return null;
            foreach (var character in text) SendKey(input, (KeyCode)((int)KeyCode.Alpha0 + character - '0'), character);
            SendKey(input, KeyCode.Return, '\n');
        }
        private static void SendKey(VisualElement input, KeyCode key, char character)
        {
            using (var evt = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = key, character = character })) input.SendEvent(evt);
            using (var evt = KeyUpEvent.GetPooled(new Event { type = EventType.KeyUp, keyCode = key, character = character })) input.SendEvent(evt);
        }
        private void SelectMenu(string action) => window.rootVisualElement.Q<ToolbarMenu>("assetSelection").menu.MenuItems()
            .OfType<DropdownMenuAction>().Single(item => item.name == action).Execute();

        private static void Click(Button button)
        {
            using (var evt = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
            using (var evt = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
        }
        private static IEnumerator WaitFor(Func<bool> condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            var deadline = EditorApplication.timeSinceStartup + 5;
            while (!condition() && EditorApplication.timeSinceStartup < deadline) yield return null;
            Assert.IsTrue(condition(), "Expected table state at line " + line);
        }
    }
}
