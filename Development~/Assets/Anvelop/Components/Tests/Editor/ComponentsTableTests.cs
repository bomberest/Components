using System;
using System.Collections;
using System.Collections.Generic;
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
    public sealed class FilterOtherComponent : IComponent { public int count; }

    public enum FilterProbeMode { Single, Burst, Auto }

    [Serializable]
    public sealed class FilterProbeComponent : IComponent
    {
        public int count;
        public bool enabled;
        public FilterProbeMode mode;
        public string label;
    }

    [Serializable]
    public sealed class SharedPreviewNested { public float threshold; }

    [Serializable]
    public sealed class SharedPreviewComponent : IComponent
    {
        public float weight;
        public bool enabled;
        public FilterProbeMode mode;
        public string text;
        public Color color;
        public Object asset;
        public int[] values;
        public SharedPreviewNested nested;
    }

    public sealed class ComponentsTableTests
    {
        private bool hadSimpleViewPreference;
        private bool previousSimpleView;
        private string folder;
        private bool hadViewsPreference;
        private string previousViews;
        private WeaponAsset[] assets;
        private ComponentsTableWindow window;
        private MultiColumnListView Table => window.rootVisualElement.Q<MultiColumnListView>();
        private ScrollView Details => window.rootVisualElement.Q<ScrollView>("selectionEditor");
        private ToolbarSearchField Filter => window.rootVisualElement.Q<ToolbarSearchField>("assetFilter");

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            hadSimpleViewPreference = EditorPrefs.HasKey(ComponentsTableWindow.SimpleViewPreferenceKey);
            previousSimpleView = EditorPrefs.GetBool(ComponentsTableWindow.SimpleViewPreferenceKey);
            EditorPrefs.SetBool(ComponentsTableWindow.SimpleViewPreferenceKey, false);
            hadViewsPreference = EditorPrefs.HasKey(ComponentsTableWindow.ViewsPreferenceKey);
            previousViews = EditorPrefs.GetString(ComponentsTableWindow.ViewsPreferenceKey);
            EditorPrefs.DeleteKey(ComponentsTableWindow.ViewsPreferenceKey);
            var name = "TableTest_" + Guid.NewGuid().ToString("N");
            folder = "Assets/" + name;
            AssetDatabase.CreateFolder("Assets", name);
            assets = Enumerable.Range(0, 6).Select(i =>
            {
                var asset = ScriptableObject.CreateInstance<WeaponAsset>();
                asset.ComponentsContainer.Add<Cost>().Amount = i;
                asset.ComponentsContainer.Add<TempTitleLocalization>().Value = "title_" + i;
                AssetDatabase.CreateAsset(asset, folder + (i < 3 ? "/GroupA" : "/GroupB") + i + ".asset");
                return asset;
            }).ToArray();
            ComponentsTableWindow.OpenFor(new Object[] { assets[0], assets[2] }, "_componentsContainer");
            window = EditorWindow.GetWindow<ComponentsTableWindow>();
            window.position = new Rect(80, 80, 1200, 700);
            Filter.value = folder;
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null) window.Close();
            if (hadViewsPreference) EditorPrefs.SetString(ComponentsTableWindow.ViewsPreferenceKey, previousViews);
            else EditorPrefs.DeleteKey(ComponentsTableWindow.ViewsPreferenceKey);
            if (hadSimpleViewPreference) EditorPrefs.SetBool(ComponentsTableWindow.SimpleViewPreferenceKey, previousSimpleView);
            else EditorPrefs.DeleteKey(ComponentsTableWindow.SimpleViewPreferenceKey);
            if (folder != null) AssetDatabase.DeleteAsset(folder);
        }

        [UnityTest]
        public IEnumerator AssetTypeSelector_OffersCompatibleTypesAndSwitchesTableWithoutStaleFilters()
        {
            var basic = ScriptableObject.CreateInstance<ComponentsBasicAsset>();
            basic.Components.Add<Cost>().Amount = 42;
            AssetDatabase.CreateAsset(basic, folder + "/Basic.asset");
            var picker = window.rootVisualElement.Q<PopupField<MonoScript>>("assetType");
            yield return WaitFor(() => picker != null && picker.worldBound.width > 0);
            Assert.IsNull(window.rootVisualElement.Q<ObjectField>("assetType"));
            Assert.AreSame(MonoScript.FromScriptableObject(assets[0]), picker.value);
            CollectionAssert.Contains(picker.choices, MonoScript.FromScriptableObject(basic));
            Assert.IsTrue(picker.choices.All(script => script != null && typeof(ScriptableObject).IsAssignableFrom(script.GetClass())
                && !script.GetClass().IsAbstract && !script.GetClass().ContainsGenericParameters
                && ComponentContainerPaths.Find(script.GetClass()).Count > 0));
            Assert.IsFalse(picker.choices.Any(script => script.GetClass() == typeof(WeaponBehaviour)
                || script.GetClass() == typeof(ComponentRequirementsProfile)));
            Filter.value = "cost > 9999";
            Assert.IsEmpty(Table.itemsSource);
            picker.value = MonoScript.FromScriptableObject(basic);
            yield return WaitFor(() => Table.itemsSource.Cast<Object>().Contains(basic));
            Assert.AreEqual("", Filter.value);
            Assert.IsTrue(Table.itemsSource.Cast<Object>().All(asset => asset.GetType() == typeof(ComponentsBasicAsset)));
            Assert.IsFalse(Table.selectedItems.Cast<Object>().Any(asset => assets.Contains(asset)));
            window.CreateGUI();
            picker = window.rootVisualElement.Q<PopupField<MonoScript>>("assetType");
            Assert.AreSame(MonoScript.FromScriptableObject(basic), picker.value);
            Assert.IsTrue(Table.itemsSource.Cast<Object>().Contains(basic));
            picker.value = MonoScript.FromScriptableObject(assets[0]);
            Filter.value = folder;
            yield return WaitFor(() => Table.itemsSource.Count == assets.Length);
            CollectionAssert.AreEquivalent(assets, Table.itemsSource);
        }

        [UnityTest]
        public IEnumerator TableButton_TransfersSelectionAndIncludesSubAssetsOnlyOfTargetType()
        {
            var sub = ScriptableObject.CreateInstance<WeaponAsset>(); sub.name = "Sub weapon";
            sub.ComponentsContainer.Add<Cost>().Amount = 12;
            AssetDatabase.AddObjectToAsset(sub, assets[0]);
            var other = ScriptableObject.CreateInstance<ComponentsAsset>();
            AssetDatabase.CreateAsset(other, folder + "/Other.asset");
            var inspector = ScriptableObject.CreateInstance<RequirementsDrawerTestWindow>();
            using (var serialized = new SerializedObject(new Object[] { assets[1], assets[4] }))
                try
                {
                    var property = serialized.FindProperty("_componentsContainer"); property.isExpanded = true;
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
            Assert.AreEqual("title_0", assets[0].ComponentsContainer.Entries.OfType<TempTitleLocalization>().Single().Value);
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
        public IEnumerator SharedValues_AreReadOnlyAndUpdateFromSource() => ExerciseSharedValues(false);

        [UnityTest]
        public IEnumerator SimpleView_SharedValuesAreReadOnlyAndUpdateFromSource() => ExerciseSharedValues(true);

        private IEnumerator ExerciseSharedValues(bool simple)
        {
            window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = simple;
            var source = ScriptableObject.CreateInstance<ComponentsAsset>();
            source.Container.Add<Cost>().Amount = 81;
            AssetDatabase.CreateAsset(source, folder + "/Shared.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[0] }, "_componentsContainer", typeof(Cost), source, true, true);
            window.Refresh(true);
            yield return WaitFor(() => simple ? CostCell(assets[0])?.Q<Label>("cellPreview")?.text == "81"
                : CostCell(assets[0])?.Q<IntegerField>()?.value == 81);
            if (simple) Assert.IsNull(CostCell(assets[0]).Q<PropertyField>());
            else Assert.IsFalse(CostCell(assets[0]).Q<IntegerField>().enabledInHierarchy);
            StringAssert.Contains("Read only", CostCell(assets[0]).tooltip);
            var sharedBadge = CostCell(assets[0]).Q<Button>("sharedSourcePicker");
            Assert.AreEqual("S", sharedBadge.text);
            StringAssert.Contains(source.name, sharedBadge.tooltip);
            Assert.IsTrue(CostCell(assets[0]).ClassListContains("acmp-table-cell-shared"));
            Assert.IsNull(CostCell(assets[2]).Q<Button>("sharedSourcePicker"));
            yield return WaitFor(() => sharedBadge.worldBound.width > 0);
            yield return null;
            var cell = CostCell(assets[0]);
            var badgeOffset = sharedBadge.worldBound.center.y - cell.worldBound.yMin;
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = cell.worldBound.center })) cell.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = cell.worldBound.center })) cell.SendEvent(up);
            yield return WaitFor(() => cell.ClassListContains("acmp-table-cell-selected"));
            yield return null;
            yield return null;
            Assert.AreEqual(badgeOffset, sharedBadge.worldBound.center.y - cell.worldBound.yMin, 0.01f,
                "Selecting a shared cell must not shift its badge.");
            Assert.AreEqual(cell.worldBound.center.y, sharedBadge.worldBound.center.y, 0.5f,
                "The shared badge must remain centered within the cell.");
            Assert.LessOrEqual(sharedBadge.worldBound.yMax, cell.worldBound.yMax);
            using (var serialized = new SerializedObject(source))
            {
                ComponentEditorOperations.Find(serialized.FindProperty("_componentsContainer"), typeof(Cost)).FindPropertyRelative("_amount").intValue = 91;
                serialized.ApplyModifiedProperties();
            }
            yield return WaitFor(() => simple ? CostCell(assets[0])?.Q<Label>("cellPreview")?.text == "91"
                : CostCell(assets[0])?.Q<IntegerField>()?.value == 91);
            source.Container.Remove<Cost>(); EditorUtility.SetDirty(source);
            window.Refresh(false);
            yield return WaitFor(() => CostCell(assets[0])?.Q<Button>()?.text == "Broken reference…");
            Assert.IsNull(CostCell(assets[0]).Q<Button>("sharedSourcePicker"));
            Assert.IsFalse(CostCell(assets[0]).ClassListContains("acmp-table-cell-shared"));
            Assert.AreEqual(2, Amount(assets[2]));
        }

        [UnityTest]
        public IEnumerator InspectorPane_HidesTheTableButtonThatWouldReopenTheTable()
        {
            SelectMenu("All assets");
            Click(window.rootVisualElement.Q<Button>("showInspector"));
            yield return WaitFor(() => Details.Query<VisualElement>(className: "acmp-inspector").ToList().Count > 0);
            Assert.IsNull(Details.Q<Button>("openTable"),
                "The Inspector pane is part of the table, so it must not offer to open it again.");
            Assert.IsNotNull(Details.Q<Button>("openValidation"),
                "The remaining header actions stay available in that pane.");
        }

        [UnityTest]
        public IEnumerator CellClick_KeepsRowSelectionWithoutForcingTheInspector()
        {
            Table.SetSelection(new[] { 0, 1 });
            yield return null;
            yield return WaitFor(() => CostCell(assets[0])?.worldBound.width > 0);
            var toggle = window.rootVisualElement.Q<Button>("showInspector");
            Assert.IsFalse(toggle.ClassListContains("acmp-inspector-open"), "The pane starts collapsed.");
            var cell = CostCell(assets[0]);
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = cell.worldBound.center })) cell.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = cell.worldBound.center })) cell.SendEvent(up);
            CollectionAssert.AreEquivalent(new[] { assets[0], assets[1] }, Table.selectedItems,
                "Clicking a cell must not drop the selected rows.");
            Assert.IsTrue(cell.ClassListContains("acmp-table-cell-selected"), "The clicked cell stays selected.");
            Assert.IsFalse(toggle.ClassListContains("acmp-inspector-open"),
                "A plain cell click must not force the Inspector pane open.");
            // Opening the pane points it at the component that was clicked.
            Click(toggle);
            yield return WaitFor(() => Details.Query<VisualElement>(className: "acmp-row").ToList()
                .Any(row => row.userData as Type == typeof(Cost) && row.Q<Foldout>()?.value == true));
        }

        [UnityTest]
        public IEnumerator ExportMenu_SeparatesSelectedAndVisibleRowsAndRespectsFiltering()
        {
            var previous = EditorGUIUtility.systemCopyBuffer;
            try
            {
                var cost = typeof(Cost).FullName + ":_amount";
                var key = typeof(TempTitleLocalization).FullName + ":_value";
                foreach (var column in Table.columns)
                    column.visible = column.name == "asset" || column.name == cost || column.name == key;
                Table.SetSelection(new[] { 1 });
                yield return null;
                ExecuteMenu("File", "Copy selected rows as TSV");
                var status = window.rootVisualElement.Q("tableStatusBar");
                Assert.IsNotNull(status.Q<Label>("assetSummary"));
                Assert.IsNotNull(status.Q<Label>("selectedCellCount"));
                Assert.IsNotNull(status.Q<HelpBox>("clipboardFeedback"));
                StringAssert.Contains("1 asset selected", status.Q<Label>("assetSummary").text);
                var lines = EditorGUIUtility.systemCopyBuffer.Split('\n');
                Assert.AreEqual(2, lines.Length, EditorGUIUtility.systemCopyBuffer);
                var headers = lines[0].Split('\t');
                Assert.AreEqual("GUID", headers[0]); Assert.AreEqual("Asset", headers[1]);
                CollectionAssert.AreEquivalent(new[] { "GUID", "Asset", "Cost · Amount", "Temp Title Localization · Value" }, headers);
                void AssertRow(string line, int assetIndex)
                {
                    var values = line.Split('\t');
                    Assert.AreEqual(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(assets[assetIndex])), values[0]);
                    Assert.AreEqual(assets[assetIndex].name, values[1]);
                    Assert.AreEqual(assetIndex.ToString(), values[Array.IndexOf(headers, "Cost · Amount")]);
                    Assert.AreEqual("title_" + assetIndex, values[Array.IndexOf(headers, "Temp Title Localization · Value")]);
                }
                AssertRow(lines[1], 1);
                // Exporting all rows is explicit and ignores the current row selection.
                ExecuteMenu("File", "Copy all visible rows as TSV");
                lines = EditorGUIUtility.systemCopyBuffer.Split('\n');
                Assert.AreEqual(7, lines.Length, EditorGUIUtility.systemCopyBuffer);
                StringAssert.Contains("6 visible rows", status.Q<HelpBox>("clipboardFeedback").text);
                Table.SetSelection(Array.Empty<int>());
                yield return null;
                var selectedAction = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:File").menu.MenuItems()
                    .OfType<DropdownMenuAction>().Single(item => item.name == "Copy selected rows as TSV");
                selectedAction.UpdateActionStatus(null);
                Assert.AreEqual(DropdownMenuAction.Status.Disabled, selectedAction.status);
                var before = EditorGUIUtility.systemCopyBuffer;
                selectedAction.Execute();
                Assert.AreEqual(before, EditorGUIUtility.systemCopyBuffer, "Empty selection must not fall back to exporting the table.");
                ExecuteMenu("File", "Copy all visible rows as TSV");
                lines = EditorGUIUtility.systemCopyBuffer.Split('\n');
                Assert.AreEqual(7, lines.Length, EditorGUIUtility.systemCopyBuffer);
                AssertRow(lines[6], 5);
                Filter.value = folder + " GroupA";
                yield return WaitFor(() => Table.itemsSource.Count == 3);
                ExecuteMenu("File", "Copy all visible rows as TSV");
                lines = EditorGUIUtility.systemCopyBuffer.Split('\n');
                Assert.AreEqual(4, lines.Length);
                AssertRow(lines[3], 2);
                Filter.value = folder + " no-matching-rows";
                yield return WaitFor(() => Table.itemsSource.Count == 0);
                var allAction = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:File").menu.MenuItems()
                    .OfType<DropdownMenuAction>().Single(item => item.name == "Copy all visible rows as TSV");
                allAction.UpdateActionStatus(null);
                Assert.AreEqual(DropdownMenuAction.Status.Disabled, allAction.status);
            }
            finally { EditorGUIUtility.systemCopyBuffer = previous; }
        }

        [UnityTest]
        public IEnumerator ColumnHeaderClick_KeepsRowSelectionAndShowsThatComponent()
        {
            Table.SetSelection(new[] { 0, 1 });
            Click(window.rootVisualElement.Q<Button>("showInspector"));
            yield return WaitFor(() => window.rootVisualElement.Q<Button>("showInspector").ClassListContains("acmp-inspector-open"));
            var header = Table.Q("header:" + typeof(Cost).FullName + ":_amount");
            Assert.IsNotNull(header, "The Cost column header exists.");
            using (var evt = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = header.worldBound.center })) header.SendEvent(evt);
            CollectionAssert.AreEquivalent(new[] { assets[0], assets[1] }, Table.selectedItems,
                "Selecting a column must not drop the selected rows.");
            Assert.IsTrue(CostCell(assets[0]).ClassListContains("acmp-table-cell-selected"),
                "Every visible cell of the column is selected.");
            yield return WaitFor(() => Details.Query<VisualElement>(className: "acmp-row").ToList()
                .Any(row => row.userData as Type == typeof(Cost) && row.Q<Foldout>()?.value == true));
        }

        [UnityTest]
        public IEnumerator Sorting_NativeView_PreservesTargetsAndRowOrderAfterEdit() => ExerciseSorting(false);

        [UnityTest]
        public IEnumerator Sorting_SimpleView_PreservesTargetsAndRowOrderAfterEdit() => ExerciseSorting(true);

        private IEnumerator ExerciseSorting(bool simple)
        {
            var names = new[] { "Zeta", "alpha", "Beta", "beta", "Gamma", "Delta" };
            var amounts = new[] { 20, 3, 3, 100, 40, 0 };
            for (var i = 0; i < assets.Length; i++)
            {
                assets[i].name = names[i];
                assets[i].ComponentsContainer.TryGet(out Cost cost); cost.Amount = amounts[i];
                EditorUtility.SetDirty(assets[i]);
            }
            assets[5].ComponentsContainer.Remove<Cost>();
            var source = ScriptableObject.CreateInstance<ComponentsAsset>(); source.Container.Add<Cost>().Amount = 10;
            AssetDatabase.CreateAsset(source, folder + "/Shared.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[3] }, "_componentsContainer", typeof(Cost), source, true, true);
            window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = simple;
            window.Refresh(false, true);
            yield return WaitFor(() => Sorted(1, 2, 3, 5, 4, 0) && Table.Q<Button>("sort:asset")?.worldBound.width > 0);
            Assert.AreEqual("↑", Table.Q<Button>("sort:asset").text);
            foreach (var column in Table.columns.Where(column => column.visible))
                Assert.IsNotNull(Table.Q<Button>("sort:" + column.name));
            Table.SetSelection(new[] { 5 });
            var cell = CostCell(assets[0]);
            using (var evt = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = cell.worldBound.center })) cell.SendEvent(evt);
            using (var evt = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = cell.worldBound.center })) cell.SendEvent(evt);
            var costKey = typeof(Cost).FullName + ":_amount";
            Click(Table.Q<Button>("sort:" + costKey));
            yield return WaitFor(() => Sorted(1, 2, 3, 0, 4, 5));
            Assert.AreSame(assets[0], window.GetContext().SelectedCells.Single().Owner);
            CollectionAssert.AreEquivalent(new[] { assets[0] }, Table.selectedItems);
            Click(Table.Q<Button>("sort:" + costKey));
            yield return WaitFor(() => Sorted(4, 0, 3, 1, 2, 5));
            Assert.AreEqual("↓", Table.Q<Button>("sort:" + costKey).text);
            SendKey(Table, KeyCode.F2, '\0');
            yield return WaitFor(() => CostCell(assets[0])?.Q<IntegerField>()?.worldBound.width > 0);
            CostCell(assets[0]).Q<IntegerField>().value = 150;
            yield return WaitFor(() => Amount(assets[0]) == 150);
            yield return new WaitForSecondsRealtime(.3f);
            Assert.IsTrue(Sorted(4, 0, 3, 1, 2, 5), "Edited rows must stay in place.");
            Click(window.rootVisualElement.Q<Button>("tableRefresh"));
            yield return WaitFor(() => Sorted(0, 4, 3, 1, 2, 5));
            CollectionAssert.AreEquivalent(new[] { assets[0] }, Table.selectedItems);
            Assert.AreEqual(3, Amount(assets[1])); Assert.AreEqual(40, Amount(assets[4])); Assert.AreEqual(10, Amount(assets[3]));
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            yield return WaitFor(() => Amount(assets[0]) == 20);
            yield return new WaitForSecondsRealtime(.3f);
            Assert.IsTrue(Sorted(0, 4, 3, 1, 2, 5), "Undo must keep the current row order too.");
            Filter.value = folder + " beta";
            yield return WaitFor(() => Sorted(3, 2));
            Assert.IsEmpty(window.GetContext().SelectedCells);
            Assert.IsEmpty(Table.selectedItems);
            Click(Table.Q<Button>("sort:asset"));
            yield return WaitFor(() => Sorted(2, 3));
            Filter.value = folder;
            yield return WaitFor(() => Sorted(1, 2, 3, 5, 4, 0));
            Click(Table.Q<Button>("sort:asset"));
            yield return WaitFor(() => Sorted(0, 4, 5, 2, 3, 1));
            window.position = new Rect(50, 50, 800, 650);
            foreach (var column in Table.columns) column.width = 500;
            var scroll = Table.Q<ScrollView>();
            yield return WaitFor(() => scroll.horizontalScroller.highValue > 100);
            scroll.horizontalScroller.value = 400;
            yield return WaitFor(() => !window.rootVisualElement.Q(className: "acmp-pinned-header").ClassListContains("acmp-hidden"));
            var pinnedSort = window.rootVisualElement.Q(className: "acmp-pinned-header").Q<Button>("sort:asset");
            Assert.AreEqual("↓", pinnedSort.text);
            Click(pinnedSort);
            yield return WaitFor(() => Sorted(1, 2, 3, 5, 4, 0));
            Assert.AreEqual("↑", pinnedSort.text);
            window.CreateGUI();
            yield return WaitFor(() => Sorted(1, 2, 3, 5, 4, 0));
        }

        [UnityTest]
        public IEnumerator Sorting_NamesWithNumbers_UseNaturalOrderInBothDirections()
        {
            var names = new[] { "w 109", "w 11", "w 111", "w 2", "w 01", "w 1" };
            for (var i = 0; i < assets.Length; i++) { assets[i].name = names[i]; EditorUtility.SetDirty(assets[i]); }
            window.Refresh(false, true);
            yield return WaitFor(() => Sorted(5, 4, 3, 1, 0, 2) && Table.Q<Button>("sort:asset")?.worldBound.width > 0);
            Click(Table.Q<Button>("sort:asset"));
            yield return WaitFor(() => Sorted(2, 0, 1, 3, 4, 5));
            var texts = new[] { "item 10", "item 2", "item 1", "item 11", "item 20", "item 3" };
            for (var i = 0; i < assets.Length; i++)
            { assets[i].ComponentsContainer.TryGet(out TempTitleLocalization title); title.Value = texts[i]; EditorUtility.SetDirty(assets[i]); }
            window.Refresh(false);
            Click(Table.Q<Button>("sort:" + typeof(TempTitleLocalization).FullName + ":_value"));
            yield return WaitFor(() => Sorted(2, 1, 5, 0, 3, 4));
        }

        [UnityTest]
        public IEnumerator Sorting_TextAndArrays_UseValuesAndLengths()
        {
            var texts = new[] { "", "zeta", "ALPHA", "alpha", "Beta", "" };
            for (var i = 0; i < assets.Length; i++)
            {
                assets[i].ComponentsContainer.TryGet(out TempTitleLocalization title); title.Value = texts[i];
                if (i < 3) assets[i].ComponentsContainer.Add<MultiEditTestComponent>().numbers = Enumerable.Range(0, i == 0 ? 10 : i == 1 ? 2 : 0).ToList();
                EditorUtility.SetDirty(assets[i]);
            }
            window.Refresh(false);
            foreach (var column in Table.columns) column.visible = column.name == "asset" || column.name.EndsWith(":_value") || column.name.EndsWith(":numbers");
            yield return null; yield return null;
            yield return WaitFor(() => Table.Q<Button>("sort:" + typeof(TempTitleLocalization).FullName + ":_value")?.worldBound.width > 0);
            Click(Table.Q<Button>("sort:" + typeof(TempTitleLocalization).FullName + ":_value"));
            yield return WaitFor(() => Sorted(0, 5, 2, 3, 4, 1));
            var numbersKey = typeof(MultiEditTestComponent).FullName + ":numbers";
            Click(Table.Q<Button>("sort:" + numbersKey));
            yield return WaitFor(() => Sorted(2, 1, 0, 3, 4, 5));
            Click(Table.Q<Button>("sort:" + numbersKey));
            yield return WaitFor(() => Sorted(0, 1, 2, 3, 4, 5));
            foreach (var asset in assets.Take(3)) { asset.ComponentsContainer.Remove<MultiEditTestComponent>(); EditorUtility.SetDirty(asset); }
            window.Refresh(false);
            yield return WaitFor(() => Sorted(0, 1, 2, 3, 4, 5) && Table.Q<Button>("sort:asset").text == "↑");
        }

        private bool Sorted(params int[] indices) => Table.itemsSource.Cast<Object>().SequenceEqual(indices.Select(index => assets[index]));

        [UnityTest]
        public IEnumerator ComplexFields_OpenSelectionEditorAndDisposeBuffersOnClose()
        {
            foreach (var asset in assets.Take(2))
            {
                asset.ComponentsContainer.Add<MultiEditTestComponent>().numbers = new System.Collections.Generic.List<int> { 1, 2 };
                EditorUtility.SetDirty(asset);
            }
            window.Refresh(false);
            Table.SetSelection(new[] { 0, 1 });
            var key = "cell:" + assets[0].EditorId() + ":" + typeof(MultiEditTestComponent).FullName + ":numbers";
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
                asset.ComponentsContainer.Add<Cost>().Amount = i;
                asset.ComponentsContainer.Add<TempTitleLocalization>().Value = "title_" + i;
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
        public IEnumerator AssetName_DoubleClickOpensInspector_F2RenamesInline_CancelAndPreserveRowOrder()
        {
            var pin = Table.Q<Button>("pin:asset");
            if (pin.ClassListContains("acmp-column-pinned")) Click(pin);
            yield return WaitFor(() => !Table.Q<Button>("pin:asset").ClassListContains("acmp-column-pinned"));
            SelectMenu("All assets");
            Assert.AreEqual(6, Table.selectedIndices.Count());
            yield return WaitFor(() => AssetName(assets[3])?.worldBound.width > 0);
            var before = AssetDatabase.GetAssetPath(assets[3]); var guid = AssetDatabase.AssetPathToGUID(before);
            DoubleClick(AssetName(assets[3]));
            CollectionAssert.AreEqual(new[] { assets[3] }, Table.selectedItems,
                "Double-clicking an asset name must leave only that asset selected.");
            yield return WaitFor(() => Details.worldBound.width > 0 && Details.Query<Label>().ToList().Any(label => label.text == "Edit selection · 1 assets"));
            Assert.IsNull(window.rootVisualElement.Q<TextField>("assetNameEditor"));
            Table.Focus(); SendKey(Table, KeyCode.F2, '\0');
            yield return WaitFor(() => window.rootVisualElement.Q<TextField>("assetNameEditor")?.worldBound.width > 0);
            var input = window.rootVisualElement.Q<TextField>("assetNameEditor");
            Assert.AreSame(AssetName(assets[3]), input.parent);
            Assert.LessOrEqual(input.worldBound.xMax, input.parent.worldBound.xMax);
            input.value = assets[0].name;
            SendKey(input, KeyCode.Return, '\n');
            Assert.IsTrue(input.ClassListContains("acmp-asset-name-error"));
            Assert.AreEqual(before, AssetDatabase.GetAssetPath(assets[3]));
            input.value = "Renamed config";
            SendKey(input, KeyCode.Return, '\n');
            yield return WaitFor(() => assets[3].name == "Renamed config" && window.rootVisualElement.Q<TextField>("assetNameEditor") == null);
            Assert.AreEqual(guid, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(assets[3])));
            Assert.IsTrue(Sorted(0, 1, 2, 3, 4, 5));
            Assert.AreEqual("Renamed config", AssetName(assets[3]).text);
            Table.SetSelection(new[] { Table.itemsSource.IndexOf(assets[0]) });
            SendKey(Table, KeyCode.F2, '\0');
            yield return WaitFor(() => window.rootVisualElement.Q<TextField>("assetNameEditor") != null);
            input = window.rootVisualElement.Q<TextField>("assetNameEditor"); input.value = "Cancelled";
            SendKey(input, KeyCode.Escape, '\0');
            Assert.IsNull(window.rootVisualElement.Q<TextField>("assetNameEditor"));
            Assert.AreEqual("GroupA0", assets[0].name);
            CollectionAssert.AreEqual(new[] { assets[0] }, Table.selectedItems);
            SendKey(Table, KeyCode.F2, '\0');
            var focused = false;
            input = window.rootVisualElement.Q<TextField>("assetNameEditor");
            Assert.IsNotNull(input);
            input.RegisterCallback<FocusInEvent>(_ => focused = true);
            yield return WaitFor(() => focused);
            input = window.rootVisualElement.Q<TextField>("assetNameEditor"); input.value = "Blurred name";
            Filter.Q("unity-text-input")?.Q<TextElement>()?.Focus();
            yield return WaitFor(() => assets[0].name == "Blurred name" && window.rootVisualElement.Q<TextField>("assetNameEditor") == null);
            var scroll = Table.Q<ScrollView>();
            pin = Table.Q<Button>("pin:asset");
            if (!pin.ClassListContains("acmp-column-pinned")) Click(pin);
            yield return WaitFor(() => Table.Q<Button>("pin:asset").ClassListContains("acmp-column-pinned"));
            foreach (var column in Table.columns) column.width = 500;
            yield return WaitFor(() => scroll.horizontalScroller.highValue > 100);
            scroll.horizontalScroller.value = 100;
            var pinned = window.rootVisualElement.Q("pinnedAssetNames");
            yield return WaitFor(() => !pinned.ClassListContains("acmp-hidden"));
            yield return null; yield return null;
            var pinnedName = pinned.Query<Label>().ToList().First(label => label.text == assets[1].name);
            DoubleClick(pinnedName);
            CollectionAssert.AreEqual(new[] { assets[1] }, Table.selectedItems,
                "Pinned asset names must forward the double-click to the table row.");
            Assert.IsNull(window.rootVisualElement.Q<TextField>("assetNameEditor"));
            Assert.IsTrue(Details.Query<Label>().ToList().Any(label => label.text == "Edit selection · 1 assets"));
            Table.Focus(); SendKey(Table, KeyCode.F2, '\0');
            input = window.rootVisualElement.Q<TextField>("assetNameEditor");
            Assert.IsNotNull(input);
            var pinnedFocused = false;
            input.RegisterCallback<FocusInEvent>(_ => pinnedFocused = true);
            yield return WaitFor(() => pinnedFocused && input.worldBound.width > 0);
            Assert.AreSame(pinnedName, input.parent);
            input.value = "Renamed pinned"; SendKey(input, KeyCode.Return, '\n');
            yield return WaitFor(() => assets[1].name == "Renamed pinned" && pinnedName.text == "Renamed pinned");
            Assert.IsTrue(Sorted(0, 1, 2, 3, 4, 5));
        }

        [UnityTest]
        public IEnumerator AssetName_FilterRecyclingCancelsTheDraft_AndCannotRenameAnotherRow()
        {
            yield return WaitFor(() => AssetName(assets[0])?.worldBound.width > 0);
            Table.SetSelection(new[] { Table.itemsSource.IndexOf(assets[0]) });
            Table.Focus();
            SendKey(Table, KeyCode.F2, '\0');
            yield return WaitFor(() => window.rootVisualElement.Q<TextField>("assetNameEditor") != null);
            window.rootVisualElement.Q<TextField>("assetNameEditor").value = "Wrong target";
            Filter.value = folder + " GroupA1";
            yield return WaitFor(() => Table.itemsSource.Count == 1 && window.rootVisualElement.Q<TextField>("assetNameEditor") == null);
            Assert.AreEqual("GroupA0", assets[0].name); Assert.AreEqual("GroupA1", assets[1].name);
        }

        [UnityTest]
        public IEnumerator ComponentChangeOnOneRow_KeepsOtherRowsBoundAndShowsTheNewField()
        {
            IntegerField untouched = null;
            yield return WaitFor(() => (untouched = CostCell(assets[1])?.Q<IntegerField>())?.worldBound.width > 0);
            Assert.IsNotNull(CostCell(assets[0])?.Q<IntegerField>(), "Every row shares the Cost column.");
            // Add and remove a component on a single row: the column set never changes,
            // so the grid must update in place instead of rebuilding every cell.
            ComponentEditorOperations.Remove(new Object[] { assets[0] }, "_componentsContainer", typeof(Cost));
            window.Refresh(false);
            yield return WaitFor(() => CostCell(assets[0])?.Q<IntegerField>() == null);
            ComponentEditorOperations.Add(new Object[] { assets[0] }, "_componentsContainer", typeof(Cost));
            window.Refresh(false);
            Assert.IsNotNull(CostCell(assets[0])?.Q<IntegerField>(), "The changed row must show the added component without a column rebuild.");
            Assert.AreSame(untouched, CostCell(assets[1])?.Q<IntegerField>(),
                "Component changes on one row must not recreate the cells of untouched rows.");
        }

        [UnityTest]
        public IEnumerator ValueFilter_ComparesNumbersByFieldAndComponentName()
        {
            yield return WaitFor(() => Table.itemsSource.Count == 6);
            Filter.value = folder + " amount > 3";
            yield return WaitFor(() => Table.itemsSource.Count == 2);
            CollectionAssert.AreEqual(new[] { assets[4], assets[5] }, Table.itemsSource.Cast<Object>().ToArray());

            // A second component with the same field name: the bare name covers both,
            // the qualified name selects one of them.
            assets[1].ComponentsContainer.Add<Ammo>().Amount = 40;
            assets[2].ComponentsContainer.Add<Ammo>().Amount = 5;
            EditorUtility.SetDirty(assets[1]); EditorUtility.SetDirty(assets[2]);
            window.Refresh(true);
            yield return WaitFor(() => Table.itemsSource.Count == 4);
            Filter.value = folder + " ammo.amount > 20";
            yield return WaitFor(() => Table.itemsSource.Count == 1);
            CollectionAssert.AreEqual(new[] { assets[1] }, Table.itemsSource.Cast<Object>().ToArray());
            Filter.value = folder + " cost.amount <= 1";
            yield return WaitFor(() => Table.itemsSource.Count == 2);
            CollectionAssert.AreEqual(new[] { assets[0], assets[1] }, Table.itemsSource.Cast<Object>().ToArray());
            Filter.value = folder + " ammo.amount = 40";
            yield return WaitFor(() => Table.itemsSource.Count == 1);
            // Rows without that component never match a condition, not even "!=".
            Filter.value = folder + " ammo.amount != 40";
            yield return WaitFor(() => Table.itemsSource.Count == 1);
            CollectionAssert.AreEqual(new[] { assets[2] }, Table.itemsSource.Cast<Object>().ToArray());
        }

        [UnityTest]
        public IEnumerator ValueFilter_ComparesTextAndReportsFieldsItCannotUse()
        {
            var hint = window.rootVisualElement.Q<Label>("filterHint");
            Assert.IsNotNull(hint);
            yield return WaitFor(() => Table.itemsSource.Count == 6);
            Assert.IsTrue(hint.ClassListContains("acmp-hidden"), "A clean query shows no filter hint.");

            assets[0].ComponentsContainer.TryGet(out TempTitleLocalization title); title.Value = "heavy gun";
            EditorUtility.SetDirty(assets[0]);
            window.Refresh(true);
            Filter.value = folder + " key = \"heavy gun\"";
            yield return WaitFor(() => Table.itemsSource.Count == 1);
            CollectionAssert.AreEqual(new[] { assets[0] }, Table.itemsSource.Cast<Object>().ToArray());
            Assert.IsTrue(hint.ClassListContains("acmp-hidden"));

            Filter.value = folder + " titlelocalization.key ~ title_1";
            yield return WaitFor(() => Table.itemsSource.Count == 1);
            CollectionAssert.AreEqual(new[] { assets[1] }, Table.itemsSource.Cast<Object>().ToArray());

            Filter.value = folder + " nosuchfield > 1";
            yield return WaitFor(() => Table.itemsSource.Count == 0);
            StringAssert.Contains("nosuchfield", hint.text);
            Assert.IsFalse(hint.ClassListContains("acmp-hidden"));

            Filter.value = folder + " key > 1";
            yield return WaitFor(() => Table.itemsSource.Count == 0);
            StringAssert.Contains("cannot compare", hint.text);

            Filter.value = folder;
            yield return WaitFor(() => Table.itemsSource.Count == 6);
            Assert.IsTrue(hint.ClassListContains("acmp-hidden"));
        }

        [UnityTest]
        public IEnumerator ValueFilter_ShortNamesCompareValuesAndKeepLegacyPathsWorking()
        {
            yield return WaitFor(() => Table.itemsSource.Count == 6);
            var hint = window.rootVisualElement.Q<Label>("filterHint");
            var guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(assets[1]));
            Filter.value = guid.ToUpperInvariant();
            yield return WaitFor(() => Table.itemsSource.Count == 1);
            CollectionAssert.AreEqual(new[] { assets[1] }, Table.itemsSource.Cast<Object>().ToArray());
            Assert.IsTrue(hint.ClassListContains("acmp-hidden"));
            Filter.value = folder + " " + guid.Substring(0, 16) + " cost = 1";
            yield return WaitFor(() => Table.itemsSource.Count == 1);
            CollectionAssert.AreEqual(new[] { assets[1] }, Table.itemsSource.Cast<Object>().ToArray());
            Filter.value = guid + " cost > 1";
            yield return WaitFor(() => Table.itemsSource.Count == 0);
            Assert.IsTrue(hint.ClassListContains("acmp-hidden"));

            Filter.value = folder + " cost > 3";
            CollectionAssert.AreEqual(new[] { assets[4], assets[5] }, Table.itemsSource.Cast<Object>().ToArray());
            Filter.value = folder + " title ~ title_1";
            CollectionAssert.AreEqual(new[] { assets[1] }, Table.itemsSource.Cast<Object>().ToArray());
            Filter.value = folder + " title.key = title_2";
            CollectionAssert.AreEqual(new[] { assets[2] }, Table.itemsSource.Cast<Object>().ToArray());
            Filter.value = folder + " cost >= 4 title !~ title_5";
            CollectionAssert.AreEqual(new[] { assets[4] }, Table.itemsSource.Cast<Object>().ToArray());
            Filter.value = folder + " " + typeof(TempTitleLocalization).FullName + "._value = title_3";
            CollectionAssert.AreEqual(new[] { assets[3] }, Table.itemsSource.Cast<Object>().ToArray());
            foreach (var asset in assets) asset.ComponentsContainer.Add<Power>().Min = Array.IndexOf(assets, asset);
            window.Refresh(false);
            Filter.value = folder + " power.min >= 4";
            CollectionAssert.AreEqual(new[] { assets[4], assets[5] }, Table.itemsSource.Cast<Object>().ToArray());
        }

        [Test]
        public void FilterCompletion_OffersShortUnambiguousNamesAndExplainsSharedFields()
        {
            var fields = new[]
            {
                new ComponentTableCell(null, typeof(Cost), "_amount"),
                new ComponentTableCell(null, typeof(Ammo), "_amount"),
                new ComponentTableCell(null, typeof(TempTitleLocalization), "_value"),
                new ComponentTableCell(null, typeof(Power), "_min"),
                new ComponentTableCell(null, typeof(Power), "_max")
            };
            CollectionAssert.Contains(ComponentTableFilterCompletion.Suggest("tit", 3, fields).Items, "title");
            CollectionAssert.Contains(ComponentTableFilterCompletion.Suggest("tit", 3, fields).Items, "title.key");
            CollectionAssert.Contains(ComponentTableFilterCompletion.Suggest("titlelocal", 10, fields).Items, "title.key");
            var power = ComponentTableFilterCompletion.Suggest("pow", 3, fields).Items;
            CollectionAssert.Contains(power, "power.min"); CollectionAssert.Contains(power, "power.max");
            Assert.IsFalse(power.Contains("power"), "Components with multiple comparable fields need a field name.");
            CollectionAssert.AreEqual(new[] { "> ", ">= ", "< ", "<= ", "= ", "!= " }, ComponentTableFilterCompletion.Suggest("cost ", 5, fields).Items);
            CollectionAssert.AreEqual(new[] { "= ", "!= ", "~ ", "!~ " }, ComponentTableFilterCompletion.Suggest("title ", 6, fields).Items);
            Assert.AreEqual(1, ComponentTableFilter.MatchingFields("cost", fields).Count);
            Assert.AreEqual(2, ComponentTableFilter.MatchingFields("amount", fields).Count);
            StringAssert.Contains("Cost / Amount", ComponentTableFilterCompletion.Describe("amount", fields));
            StringAssert.Contains("Ammo / Amount", ComponentTableFilterCompletion.Describe("amount", fields));
            Assert.IsEmpty(ComponentTableFilter.MatchingFields("power", fields));
        }

        [Test]
        public void FilterCompletion_DoesNotOfferAliasesThatCollideWithAnotherComponent()
        {
            var fields = new[]
            {
                new ComponentTableCell(null, typeof(FilterProbeComponent), "mode"),
                new ComponentTableCell(null, typeof(FilterOtherComponent), "count")
            };
            var items = ComponentTableFilterCompletion.Suggest("filter", 6, fields).Items;
            Assert.IsFalse(items.Contains("filter"));
            CollectionAssert.Contains(items, "filterprobe");
            CollectionAssert.Contains(items, "filterother");
            Assert.IsEmpty(ComponentTableFilter.MatchingFields("filter", fields));
            CollectionAssert.AreEqual(new[] { fields[0] }, ComponentTableFilter.MatchingFields("filterprobe.mode", fields));
            CollectionAssert.AreEqual(new[] { "Single", "Burst", "Auto" }, ComponentTableFilterCompletion.Suggest("filterprobe = ", 14, fields).Items);
        }

        [Test]
        public void FilterCompletion_SuggestsFieldsOperatorsAndValues()
        {
            var fields = new List<ComponentTableCell>
            {
                new ComponentTableCell(null, typeof(Cost), "_amount"),
                new ComponentTableCell(null, typeof(Ammo), "_amount"),
                new ComponentTableCell(null, typeof(TempTitleLocalization), "_value"),
                new ComponentTableCell(null, typeof(FilterProbeComponent), "count"),
                new ComponentTableCell(null, typeof(FilterProbeComponent), "enabled"),
                new ComponentTableCell(null, typeof(FilterProbeComponent), "mode"),
                new ComponentTableCell(null, typeof(FilterProbeComponent), "label")
            };

            // Fields: the bare name ranks before the component-qualified ones, and
            // columns that share no text with the token are left out.
            var names = ComponentTableFilterCompletion.Suggest("am", 2, fields).Items;
            Assert.AreEqual("amount", names[0]);
            CollectionAssert.Contains(names, "ammo.amount");
            Assert.IsFalse(names.Contains("key"));

            // Operators follow the field type.
            CollectionAssert.AreEqual(new[] { "> ", ">= ", "< ", "<= ", "= ", "!= " },
                ComponentTableFilterCompletion.Suggest("count ", 6, fields).Items);
            CollectionAssert.AreEqual(new[] { "= ", "!= ", "~ ", "!~ " },
                ComponentTableFilterCompletion.Suggest("label ", 6, fields).Items);

            // Values: enums and booleans are enumerated, numbers are typed by hand.
            CollectionAssert.AreEqual(new[] { "Single", "Burst", "Auto" },
                ComponentTableFilterCompletion.Suggest("mode = ", 7, fields).Items);
            CollectionAssert.AreEqual(new[] { "true", "false" },
                ComponentTableFilterCompletion.Suggest("enabled = ", 10, fields).Items);
            Assert.IsEmpty(ComponentTableFilterCompletion.Suggest("count > ", 8, fields).Items);

            // The caret picks the token, not the end of the text.
            var middle = ComponentTableFilterCompletion.Suggest("key mode", 3, fields);
            CollectionAssert.Contains(middle.Items, "key");
            Assert.AreEqual(0, middle.Start);
            Assert.AreEqual(3, middle.End);
        }

        [UnityTest]
        public IEnumerator FilterCompletion_PopupCompletesAndClosesBeforeClearingSelection()
        {
            var popup = window.rootVisualElement.Q("filterCompletion");
            var input = Filter.Q("unity-text-input");
            window.Focus();
            yield return WaitFor(() => input.panel != null && input.worldBound.height > 0);
            yield return null;
            Assert.IsNotNull(popup, "The filter popup exists.");
            Assert.IsNotNull(input, "The search field exposes its text input.");
            SelectMenu("All assets");
            Assert.IsNotEmpty(Table.selectedIndices);
            input.Focus();
            yield return null;
            Filter.value = folder + " t";
            yield return null;
            CaretToEnd(Filter);
            Press(input, KeyCode.RightArrow);
            yield return WaitFor(() => !popup.ClassListContains("acmp-hidden") && popup.childCount > 0);
            var suggestion = (popup.Children().First() as Label)?.text;
            Assert.IsFalse(string.IsNullOrEmpty(suggestion));
            var before = Filter.value;
            Press(input, KeyCode.Return);
            yield return null;
            Assert.AreNotEqual(before, Filter.value, "Enter completes the highlighted suggestion.");
            StringAssert.Contains(suggestion, Filter.value);
            Assert.IsTrue(popup.ClassListContains("acmp-hidden"), "The popup closes after completing.");

            // Escape only closes the suggestions; the table selection survives.
            Filter.value = folder;
            SelectMenu("All assets");
            input.Focus();
            yield return null;
            Filter.value = folder + " t";
            yield return null;
            CaretToEnd(Filter);
            Press(input, KeyCode.RightArrow);
            yield return WaitFor(() => !popup.ClassListContains("acmp-hidden"));
            Press(input, KeyCode.Escape);
            yield return null;
            Assert.IsTrue(popup.ClassListContains("acmp-hidden"), "Escape closes the suggestions.");
            Assert.IsNotEmpty(Table.selectedIndices, "Escape must not clear the selection while completing.");
        }

        [UnityTest]
        public IEnumerator FilterCompletion_ArrowKeysKeepTheHighlightedRow()
        {
            var popup = window.rootVisualElement.Q("filterCompletion");
            var input = Filter.Q("unity-text-input");
            window.Focus();
            yield return WaitFor(() => input.panel != null && input.worldBound.height > 0);
            yield return null;
            Assert.IsNotNull(popup);
            Assert.IsNotNull(input);
            input.Focus();
            yield return null;
            Filter.value = folder + " t";
            yield return null;
            CaretToEnd(Filter);
            Press(input, KeyCode.RightArrow);
            yield return WaitFor(() => !popup.ClassListContains("acmp-hidden") && popup.childCount > 2);
            Assert.IsTrue(Highlighted(popup, 0), "The first suggestion starts highlighted.");
            Press(input, KeyCode.DownArrow);
            yield return null;
            Assert.IsTrue(Highlighted(popup, 1), "Down moves the highlight to the next suggestion.");
            Assert.IsFalse(Highlighted(popup, 0), "The release of the key must not reset the list.");
            Press(input, KeyCode.DownArrow);
            yield return null;
            Assert.IsTrue(Highlighted(popup, 2));
            Press(input, KeyCode.UpArrow);
            yield return null;
            Assert.IsTrue(Highlighted(popup, 1), "Up moves the highlight back.");
        }

        [UnityTest]
        public IEnumerator FilterCompletion_ClickKeepsFocusInTheSearchBox()
        {
            var popup = window.rootVisualElement.Q("filterCompletion");
            var input = Filter.Q("unity-text-input");
            window.Focus();
            yield return WaitFor(() => input.panel != null && input.worldBound.height > 0);
            yield return null;
            Assert.IsNotNull(popup);
            Assert.IsNotNull(input);
            input.Focus();
            yield return null;
            Filter.value = folder + " t";
            yield return null;
            CaretToEnd(Filter);
            Press(input, KeyCode.RightArrow);
            yield return WaitFor(() => !popup.ClassListContains("acmp-hidden") && popup.childCount > 1);
            var suggestion = (popup.Children().First() as Label)?.text;
            var row = popup.Children().First();
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = row.worldBound.center })) row.SendEvent(down);
            yield return null;
            // The popup is gone by now, so the release lands on the table like a real click.
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = Table.worldBound.center })) Table.SendEvent(up);
            yield return null;
            Assert.IsTrue(popup.ClassListContains("acmp-hidden"), "The list closes after a click.");
            StringAssert.Contains(suggestion, Filter.value);
            var focused = input.panel?.focusController?.focusedElement as VisualElement;
            Assert.IsTrue(focused != null && (Filter == focused || Filter.Contains(focused)),
                "The search field keeps focus so typing can continue after a click.");
        }

        [UnityTest]
        public IEnumerator SharedSourceMenu_ShowsTheSourceInTheInspectorPane()
        {
            var source = ScriptableObject.CreateInstance<ComponentsAsset>();
            source.Container.Add<Cost>().Amount = 81;
            AssetDatabase.CreateAsset(source, folder + "/Shared.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[0] }, "_componentsContainer", typeof(Cost), source, true, true);
            window.Refresh(true);
            var sharedTab = window.rootVisualElement.Q<Button>("sharedInspectorTab");
            var rowTab = window.rootVisualElement.Q<Button>("rowInspectorTab");
            Assert.IsNotNull(sharedTab, "The pane offers a shared value tab.");
            Assert.IsNotNull(rowTab, "The pane offers a row tab.");
            Assert.IsFalse(sharedTab.enabledSelf, "The shared tab needs a source before it can show one.");
            yield return WaitFor(() => CostCell(assets[0])?.Q<IntegerField>()?.worldBound.width > 0);
            // Sharing / Open source is the menu path into the shared inspector.
            var menu = new DropdownMenu();
            window.BuildCellMenu(menu, new ComponentTableCell(assets[0], typeof(Cost), "_amount"));
            menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Sharing/Open source").Execute();
            yield return WaitFor(() => sharedTab.ClassListContains("acmp-inspector-tab-active"));
            Assert.IsTrue(window.rootVisualElement.Q<Button>("showInspector").ClassListContains("acmp-inspector-open"),
                "Open source forces the Inspector pane open.");
            yield return WaitFor(() => Details.Query<VisualElement>(className: "acmp-row").ToList().Count > 0);
            Assert.IsTrue(Details.Query<Label>(className: "acmp-section-title").ToList()
                    .Any(label => label.text.Contains(source.name)),
                "The pane inspects the shared source, not the selected rows.");
            // Clicking a row brings the row inspector back.
            Table.SetSelection(new[] { 1 });
            yield return WaitFor(() => rowTab.ClassListContains("acmp-inspector-tab-active"));
            Assert.IsFalse(sharedTab.ClassListContains("acmp-inspector-tab-active"));
            yield return WaitFor(() => Details.Query<Label>(className: "acmp-section-title").ToList()
                .Any(label => label.text.StartsWith("Edit selection")));
        }

        [UnityTest]
        public IEnumerator SharedCellButton_MarksWhichAssetsOwnTheComponentAndReplacesTheSource()
        {
            var source = ScriptableObject.CreateInstance<ComponentsAsset>();
            source.Container.Add<Cost>().Amount = 81;
            AssetDatabase.CreateAsset(source, folder + "/Shared.asset");
            var other = ScriptableObject.CreateInstance<ComponentsAsset>();
            other.Container.Add<Cost>().Amount = 12;
            AssetDatabase.CreateAsset(other, folder + "/Other.asset");
            var unrelated = ScriptableObject.CreateInstance<ComponentsAsset>();
            unrelated.Container.Add<TempTitleLocalization>().Value = "unrelated";
            AssetDatabase.CreateAsset(unrelated, folder + "/Unrelated.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[0] }, "_componentsContainer", typeof(Cost), source, true, true);
            window.Refresh(true);
            EditorWindow picker = null;
            try
            {
                yield return WaitFor(() => CostCell(assets[0])?.Q<Button>("sharedSourcePicker")?.worldBound.width > 0);
                Click(CostCell(assets[0]).Q<Button>("sharedSourcePicker"));
                yield return null;
                yield return null;
                picker = Resources.FindObjectsOfTypeAll<EditorWindow>()
                    .FirstOrDefault(item => item.titleContent != null && item.titleContent.text == "Choose Shared Source");
                Assert.IsNotNull(picker, "The cell button opens the Choose Shared Source window.");
                Assert.IsNull(picker.rootVisualElement.Query<ObjectField>().ToList()
                        .FirstOrDefault(field => field.label == "Source asset"),
                    "The window lists the assets instead of asking for a source asset.");
                var list = picker.rootVisualElement.Q<ListView>();
                Assert.IsNotNull(list);
                var candidates = list.itemsSource.Cast<ComponentPickerWindow.SourceCandidate>().ToList();
                var byAsset = candidates.ToDictionary(candidate => candidate.Asset);
                Assert.IsTrue(byAsset[source].HasComponent, "The current source owns the component.");
                Assert.IsTrue(byAsset[other].HasComponent);
                Assert.IsFalse(byAsset[unrelated].HasComponent, "An asset without the component is listed as missing.");
                Assert.AreEqual("Amount: 81", byAsset[source].ValuePreview);
                Assert.AreEqual("Amount: 12", byAsset[other].ValuePreview);
                Assert.IsEmpty(byAsset[unrelated].ValuePreview);
                yield return WaitFor(() => list.Query<VisualElement>(className: "acmp-picker-row").ToList()
                    .Any(row => row.Q<Label>("componentNamespace").text == AssetDatabase.GetAssetPath(source) && row.Q<Label>("componentValue").worldBound.height > 0));
                var sourceRow = list.Query<VisualElement>(className: "acmp-picker-row").ToList()
                    .First(row => row.Q<Label>("componentNamespace").text == AssetDatabase.GetAssetPath(source));
                Assert.AreEqual("Amount: 81", sourceRow.Q<Label>("componentValue").text);
                StringAssert.Contains("Amount: 81", sourceRow.tooltip);
                Assert.Greater(sourceRow.worldBound.height, 44, "Source rows reserve a separate line for values.");
                Assert.IsEmpty(picker.rootVisualElement.Query<PropertyField>().ToList(), "Previews must not create editable inspectors per asset.");
                Assert.Less(candidates.FindIndex(candidate => candidate.Asset == other),
                    candidates.FindIndex(candidate => candidate.Asset == unrelated),
                    "Assets that own the component come first.");
                var summary = picker.rootVisualElement.Query<Label>(className: "acmp-muted").ToList()
                    .FirstOrDefault(label => label.text.Contains("own"));
                Assert.IsNotNull(summary, "The window counts the assets that own the component.");
                StringAssert.Contains("Cost", summary.text);
                var use = picker.rootVisualElement.Query<Button>().ToList().Single(button => button.text == "Use shared reference");
                // A missing asset is visible, marked, and cannot be used.
                var missing = candidates.FindIndex(candidate => candidate.Asset == unrelated);
                list.selectedIndex = missing;
                yield return null;
                yield return WaitFor(() => list.Query<VisualElement>(className: "acmp-picker-row").ToList()
                    .Any(row => row.Q<Label>("componentNamespace")?.text == AssetDatabase.GetAssetPath(unrelated)));
                var missingRow = list.Query<VisualElement>(className: "acmp-picker-row").ToList()
                    .First(row => row.Q<Label>("componentNamespace").text == AssetDatabase.GetAssetPath(unrelated));
                StringAssert.StartsWith("Missing", missingRow.Q<Label>("addedBadge").text);
                Assert.AreEqual("—", missingRow.Q<Label>("componentValue").text, "Recycled rows must not keep another asset's values.");
                Assert.IsFalse(use.enabledSelf, "An asset without the component cannot be applied.");
                var status = picker.rootVisualElement.Q<Label>("sourceStatus");
                Assert.IsFalse(status.ClassListContains("acmp-hidden"));
                StringAssert.Contains(unrelated.name, status.text);
                // Picking an asset that owns the component replaces the source.
                list.selectedIndex = candidates.FindIndex(candidate => candidate.Asset == other);
                yield return null;
                Assert.IsTrue(use.enabledSelf);
                Assert.IsTrue(status.ClassListContains("acmp-hidden"));
                Click(use);
                yield return null;
                Assert.AreSame(other, ComponentTableClipboard.Source(new ComponentTableCell(assets[0], typeof(Cost), "_amount"), "_componentsContainer"),
                    "Use shared reference points the component at the selected asset.");
                yield return WaitFor(() => CostCell(assets[0])?.Q<IntegerField>()?.value == 12);
            }
            finally
            {
                if (picker != null) picker.Close();
            }
        }

        [UnityTest]
        public IEnumerator SharedPicker_PreviewsTypedAndNestedValues_AndRefreshPreservesSelectedSource()
        {
            var first = ScriptableObject.CreateInstance<ComponentsAsset>();
            var values = first.Container.Add<SharedPreviewComponent>();
            values.weight = 0.125f; values.enabled = true; values.mode = FilterProbeMode.Burst;
            values.text = "Line one\nLine two"; values.color = Color.red; values.asset = assets[1];
            values.values = new[] { 1, 2, 3 }; values.nested = new SharedPreviewNested { threshold = 0.75f };
            AssetDatabase.CreateAsset(first, folder + "/First.asset");
            var second = ScriptableObject.CreateInstance<ComponentsAsset>(); second.Container.Add<SharedPreviewComponent>().weight = 2.5f;
            AssetDatabase.CreateAsset(second, folder + "/Second.asset");
            var before = EditorJsonUtility.ToJson(first);
            ComponentPickerWindow picker = null;
            try
            {
                using (var serialized = new SerializedObject(assets[0]))
                    ComponentPickerWindow.ShowReference(serialized, "_componentsContainer", typeof(SharedPreviewComponent), first);
                yield return null; yield return null;
                picker = Resources.FindObjectsOfTypeAll<ComponentPickerWindow>().Single();
                var list = picker.rootVisualElement.Q<ListView>();
                var candidates = list.itemsSource.Cast<ComponentPickerWindow.SourceCandidate>().ToList();
                var preview = candidates.Single(candidate => candidate.Asset == first).ValuePreview;
                foreach (var expected in new[] { "Weight: 0.125", "Enabled: True", "Mode: Burst", "Text: \"Line one ↵ Line two\"",
                    "Color: #FF0000FF", "Asset: " + assets[1].name, "Values: 3 items", "Nested.Threshold: 0.75" })
                    StringAssert.Contains(expected, preview);
                Assert.AreEqual(before, EditorJsonUtility.ToJson(first), "Reading previews must leave serialized source values unchanged.");
                list.selectedIndex = candidates.FindIndex(candidate => candidate.Asset == second);
                using (var serialized = new SerializedObject(second))
                {
                    var component = ComponentEditorOperations.Find(serialized.FindProperty("_componentsContainer"), typeof(SharedPreviewComponent));
                    component.FindPropertyRelative("weight").floatValue = 4.5f;
                    serialized.ApplyModifiedProperties();
                }
                window.Focus(); yield return null;
                picker.Focus(); yield return null;
                yield return WaitFor(() => ((ComponentPickerWindow.SourceCandidate)list.selectedItem).ValuePreview.Contains("Weight: 4.5"));
                Assert.AreSame(second, ((ComponentPickerWindow.SourceCandidate)list.selectedItem).Asset, "Updating previews preserves the chosen source.");
                StringAssert.Contains("Weight: 4.5", ((ComponentPickerWindow.SourceCandidate)list.selectedItem).ValuePreview);
                yield return WaitFor(() => list.Query<Label>("componentValue").ToList().Any(label => label.text.Contains("Weight: 4.5")));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                yield return WaitFor(() => ((ComponentPickerWindow.SourceCandidate)list.selectedItem).ValuePreview.Contains("Weight: 2.5"));
                Assert.AreSame(second, ((ComponentPickerWindow.SourceCandidate)list.selectedItem).Asset);
                Assert.IsEmpty(picker.rootVisualElement.Query<PropertyField>().ToList());
            }
            finally { if (picker != null) picker.Close(); }
        }

        [UnityTest]
        public IEnumerator SharedCellDoubleClick_ForcesTheSharedInspector()
        {
            var source = ScriptableObject.CreateInstance<ComponentsAsset>();
            source.Container.Add<Cost>().Amount = 81;
            AssetDatabase.CreateAsset(source, folder + "/Shared.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[0] }, "_componentsContainer", typeof(Cost), source, true, true);
            window.Refresh(true);
            var sharedTab = window.rootVisualElement.Q<Button>("sharedInspectorTab");
            var toggle = window.rootVisualElement.Q<Button>("showInspector");
            yield return WaitFor(() => CostCell(assets[0])?.Q<IntegerField>()?.worldBound.width > 0);
            var cell = CostCell(assets[0]);
            // A single click selects the cell and leaves the pane as it is.
            ClickCell(cell, 1);
            Assert.IsFalse(toggle.ClassListContains("acmp-inspector-open"),
                "A single click must not force the Inspector pane open.");
            // A double click forces the shared inspector open on that source.
            ClickCell(cell, 2);
            yield return WaitFor(() => sharedTab.ClassListContains("acmp-inspector-tab-active"));
            Assert.IsTrue(toggle.ClassListContains("acmp-inspector-open"),
                "A shared cell double click forces the shared inspector open.");
            yield return WaitFor(() => Details.Query<Label>(className: "acmp-section-title").ToList()
                .Any(label => label.text.Contains(source.name)));
            // Collapsing it again and single-clicking the selected cell must not reopen it.
            Click(toggle);
            yield return WaitFor(() => !toggle.ClassListContains("acmp-inspector-open"));
            ClickCell(cell, 1);
            Assert.IsFalse(toggle.ClassListContains("acmp-inspector-open"),
                "A single click keeps the pane collapsed.");
            Assert.IsTrue(sharedTab.ClassListContains("acmp-inspector-tab-active"),
                "The source tab is still the active one.");
        }

        private static void ClickCell(VisualElement cell, int clickCount)
        {
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, clickCount = clickCount, mousePosition = cell.worldBound.center })) cell.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = cell.worldBound.center })) cell.SendEvent(up);
        }

        private static bool Highlighted(VisualElement popup, int index) =>
            popup.Children().ElementAt(index).ClassListContains("acmp-filter-option-selected");

        private void CaretToEnd(ToolbarSearchField search)
        {
            var length = search.value?.Length ?? 0;
            var input = search.Q("unity-text-input");
            if (input is ITextSelection selection) { selection.selectIndex = length; selection.cursorIndex = length; return; }
            if (input?.Q<TextElement>()?.selection is ITextSelection nested)
            { nested.selectIndex = length; nested.cursorIndex = length; }
        }

        private static void Press(VisualElement element, KeyCode key)
        {
            using (var down = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = key })) element.SendEvent(down);
            using (var up = KeyUpEvent.GetPooled(new Event { type = EventType.KeyUp, keyCode = key })) element.SendEvent(up);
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

        private VisualElement CostCell(Object asset) => Table.Q<VisualElement>("cell:" + asset.EditorId() + ":" + typeof(Cost).FullName + ":_amount");
        private static int Amount(WeaponAsset asset) { asset.ComponentsContainer.TryGet(out Cost cost); return cost.Amount; }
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
        private void SelectMenu(string action) => ExecuteMenu("Selection", action);
        private void ExecuteMenu(string menu, string action) => window.rootVisualElement.Q<ToolbarMenu>("tableMenu:" + menu).menu.MenuItems()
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
