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
    public sealed class ComponentsTableSavedFiltersTests
    {
        private ComponentsTableWindow window;
        private string folder;
        private WeaponAsset[] assets;
        private ComponentsBasicAsset basic;
        private bool hadData, hadVisibility;
        private string data, theme;
        private bool visibility;
        private TreeView Filters => window.rootVisualElement.Q<TreeView>("savedFiltersList");
        private ToolbarSearchField Search => window.rootVisualElement.Q<ToolbarSearchField>("assetFilter");
        private MultiColumnListView Table => window.rootVisualElement.Q<MultiColumnListView>("assetTable");

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics.");
            hadData = EditorPrefs.HasKey(ComponentTableSavedFilters.PreferenceKey); data = EditorPrefs.GetString(ComponentTableSavedFilters.PreferenceKey);
            hadVisibility = EditorPrefs.HasKey(ComponentsTableWindow.SavedFiltersVisibilityPreferenceKey);
            visibility = EditorPrefs.GetBool(ComponentsTableWindow.SavedFiltersVisibilityPreferenceKey);
            theme = ComponentsTableThemes.Current.Id;
            EditorPrefs.DeleteKey(ComponentTableSavedFilters.PreferenceKey); EditorPrefs.SetBool(ComponentsTableWindow.SavedFiltersVisibilityPreferenceKey, false);
            var name = "SavedFiltersTest_" + Guid.NewGuid().ToString("N"); folder = "Assets/" + name; AssetDatabase.CreateFolder("Assets", name);
            assets = Enumerable.Range(0, 3).Select(index =>
            {
                var asset = ScriptableObject.CreateInstance<WeaponAsset>(); asset.ComponentsContainer.Add<Cost>().Amount = (index + 1) * 10;
                AssetDatabase.CreateAsset(asset, folder + "/Weapon" + (index + 1) + ".asset"); return asset;
            }).ToArray();
            basic = ScriptableObject.CreateInstance<ComponentsBasicAsset>(); basic.Components.Add<Cost>().Amount = 99;
            AssetDatabase.CreateAsset(basic, folder + "/Basic.asset");
            OpenTable();
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null) window.Close();
            ComponentsTableThemes.Set(theme);
            if (hadData) EditorPrefs.SetString(ComponentTableSavedFilters.PreferenceKey, data); else EditorPrefs.DeleteKey(ComponentTableSavedFilters.PreferenceKey);
            if (hadVisibility) EditorPrefs.SetBool(ComponentsTableWindow.SavedFiltersVisibilityPreferenceKey, visibility); else EditorPrefs.DeleteKey(ComponentsTableWindow.SavedFiltersVisibilityPreferenceKey);
            if (folder != null) AssetDatabase.DeleteAsset(folder);
        }

        private void OpenTable()
        {
            ComponentsTableWindow.OpenFor(new Object[] { assets[0] }, "_componentsContainer");
            window = EditorWindow.GetWindow<ComponentsTableWindow>(); window.position = new Rect(80, 80, 1200, 700);
            Search.value = folder;
        }

        [Test]
        public void Storage_RoundTripsQueries_GroupsNaturally_AndAddsSuffixesForNameConflicts()
        {
            var query = "cost >= 20 title ~ \"laser gun\"\nis:missing";
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "  Weapon 11  ", query, "  Balance 10  "));
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Weapon 2", "cost > 2", "balance 10"));
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Weapon 2", "cost > 99", "Balance 2"));
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Weapon 2", "cost < 0", ""));
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "weapon 2", "cost > 5", "BALANCE 10"));
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Weapon 2", "cost > 6", "Balance 10"));
            Assert.IsNotNull(ComponentTableSavedFilters.Save(null, "", "cost > 5", ""));
            Assert.IsNotNull(ComponentTableSavedFilters.Save(null, "Empty", " ", ""));
            Assert.IsNotNull(ComponentTableSavedFilters.Save("missing-id", "Lost", "cost > 5", ""));
            var entries = ComponentTableSavedFilters.All();
            CollectionAssert.AreEqual(new[] { "", "Balance 2", "Balance 10", "Balance 10", "Balance 10", "Balance 10" }, entries.Select(entry => entry.Group));
            CollectionAssert.AreEqual(new[] { "Weapon 2", "weapon 2 (2)", "Weapon 2 (3)", "Weapon 11" }, entries.Where(entry => entry.Group == "Balance 10").Select(entry => entry.Name));
            Assert.AreEqual(query, entries.Last().Query);
            entries[0].Name = "Unsaved change";
            Assert.AreEqual("Weapon 2", ComponentTableSavedFilters.All()[0].Name);
            CollectionAssert.AreEqual(new[] { "Balance 2", "Balance 10" }, ComponentTableSavedFilters.Groups());
            Assert.IsNull(ComponentTableSavedFilters.RenameGroup("Balance 2", "Balance 10"));
            Assert.AreEqual("Balance 10 (2)", ComponentTableSavedFilters.All().Single(entry => entry.Query == "cost > 99").Group);
            Assert.IsNull(ComponentTableSavedFilters.RenameGroup("Balance 10", "Damage"));
            Assert.AreEqual(4, ComponentTableSavedFilters.All().Count(entry => entry.Group == "Damage"));
        }

        [Test]
        public void SaveRenameMoveAndDelete_SupportUndoRedo_AndKeepEmptyGroupsInStorage()
        {
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Cost", "cost > 10", "Balance"));
            var original = ComponentTableSavedFilters.All().Single();
            Undo.PerformUndo();
            Assert.IsFalse(EditorPrefs.HasKey(ComponentTableSavedFilters.PreferenceKey));
            Assert.IsEmpty(ComponentTableSavedFilters.All()); Assert.IsEmpty(ComponentTableSavedFilters.Groups());
            Undo.PerformRedo();
            Assert.AreEqual(original.Id, ComponentTableSavedFilters.All().Single().Id);
            Assert.IsNull(ComponentTableSavedFilters.Move(original.Id, "Validation"));
            CollectionAssert.AreEqual(new[] { "Balance", "Validation" }, ComponentTableSavedFilters.Groups());
            Undo.PerformUndo();
            Assert.AreEqual("Balance", ComponentTableSavedFilters.All().Single().Group);
            CollectionAssert.AreEqual(new[] { "Balance" }, ComponentTableSavedFilters.Groups());
            Undo.PerformRedo();
            Assert.AreEqual("Validation", ComponentTableSavedFilters.All().Single().Group);
            Assert.IsNull(ComponentTableSavedFilters.RenameGroup("Balance", "Empty group"));
            Undo.PerformUndo();
            CollectionAssert.AreEqual(new[] { "Balance", "Validation" }, ComponentTableSavedFilters.Groups());
            Undo.PerformRedo();
            ComponentTableSavedFilters.Remove(original.Id);
            Assert.IsEmpty(ComponentTableSavedFilters.All());
            CollectionAssert.AreEqual(new[] { "Empty group", "Validation" }, ComponentTableSavedFilters.Groups());
            Undo.PerformUndo();
            Assert.AreEqual(original.Id, ComponentTableSavedFilters.All().Single().Id);
            Undo.PerformRedo();
            Assert.IsEmpty(ComponentTableSavedFilters.All());
            StringAssert.Contains("Empty group", EditorPrefs.GetString(ComponentTableSavedFilters.PreferenceKey));
        }

        [Test]
        public void RenameConflicts_UseTheNextFreeSuffix_WithoutStackingSuffixesOrChangingOtherFilters()
        {
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Cost", "cost = 1", "Balance"));
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Cost", "cost = 2", "Balance"));
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Cost (2)", "cost = 3", "Balance"));
            var entry = ComponentTableSavedFilters.All().Single(item => item.Query == "cost = 3");
            Assert.AreEqual("Cost (3)", entry.Name);
            Assert.IsNull(ComponentTableSavedFilters.Save(entry.Id, "Cost", entry.Query, entry.Group));
            Assert.AreEqual("Cost (3)", ComponentTableSavedFilters.All().Single(item => item.Id == entry.Id).Name);
            Assert.IsNull(ComponentTableSavedFilters.Save(entry.Id, "Renamed", entry.Query, entry.Group));
            Undo.PerformUndo();
            Assert.AreEqual("Cost (3)", ComponentTableSavedFilters.All().Single(item => item.Id == entry.Id).Name);
            Undo.PerformRedo();
            Assert.AreEqual("Renamed", ComponentTableSavedFilters.All().Single(item => item.Id == entry.Id).Name);
            Assert.AreEqual("Cost", ComponentTableSavedFilters.All().Single(item => item.Query == "cost = 1").Name);
            Assert.AreEqual("Cost (2)", ComponentTableSavedFilters.All().Single(item => item.Query == "cost = 2").Name);
        }

        [Test]
        public void DuplicateGroupsAndFilters_CreateIndependentIds_AndUndoTheEntireOperation()
        {
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Cost", "cost > 10", "Balance"));
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Missing", "is:missing", "Balance"));
            var originals = ComponentTableSavedFilters.All();
            Assert.IsNull(ComponentTableSavedFilters.Duplicate(originals.Single(entry => entry.Name == "Cost").Id));
            var copy = ComponentTableSavedFilters.All().Single(entry => entry.Name == "Cost (2)");
            Assert.AreEqual("cost > 10", copy.Query); Assert.AreEqual("Balance", copy.Group);
            Assert.IsFalse(originals.Any(entry => entry.Id == copy.Id));
            Undo.PerformUndo(); Assert.AreEqual(2, ComponentTableSavedFilters.All().Count);
            Undo.PerformRedo(); Assert.AreEqual(copy.Id, ComponentTableSavedFilters.All().Single(entry => entry.Name == "Cost (2)").Id);
            Assert.IsNull(ComponentTableSavedFilters.DuplicateGroup("Balance"));
            var groupCopy = ComponentTableSavedFilters.All().Where(entry => entry.Group == "Balance (2)").ToList();
            CollectionAssert.AreEqual(new[] { "Cost", "Cost (2)", "Missing" }, groupCopy.Select(entry => entry.Name));
            CollectionAssert.AreEqual(new[] { "cost > 10", "cost > 10", "is:missing" }, groupCopy.Select(entry => entry.Query));
            Assert.AreEqual(6, ComponentTableSavedFilters.All().Select(entry => entry.Id).Distinct().Count());
            Undo.PerformUndo(); Assert.AreEqual(3, ComponentTableSavedFilters.All().Count);
            CollectionAssert.AreEqual(new[] { "Balance" }, ComponentTableSavedFilters.Groups());
            Undo.PerformRedo(); Assert.AreEqual(6, ComponentTableSavedFilters.All().Count);
            Assert.IsNull(ComponentTableSavedFilters.DuplicateGroup("Balance"));
            CollectionAssert.AreEqual(new[] { "Balance", "Balance (2)", "Balance (3)" }, ComponentTableSavedFilters.Groups());
            ComponentTableSavedFilters.RemoveGroup("Balance (2)");
            Assert.IsFalse(ComponentTableSavedFilters.All().Any(entry => entry.Group == "Balance (2)"));
            Undo.PerformUndo(); Assert.AreEqual(3, ComponentTableSavedFilters.All().Count(entry => entry.Group == "Balance (2)"));
        }

        [Test]
        public void EmptyAndUngroupedGroups_CanBeDuplicated_AndTheDefaultCannotBeDeletedOrRenamed()
        {
            Assert.IsNull(ComponentTableSavedFilters.AddGroup("Balance"));
            Assert.IsNull(ComponentTableSavedFilters.AddGroup("Balance"));
            Assert.IsNull(ComponentTableSavedFilters.DuplicateGroup("Balance"));
            CollectionAssert.AreEqual(new[] { "Balance", "Balance (2)", "Balance (3)" }, ComponentTableSavedFilters.Groups());
            Assert.IsEmpty(ComponentTableSavedFilters.All());
            Assert.IsNull(ComponentTableSavedFilters.DuplicateGroup("Ungrouped"));
            CollectionAssert.Contains(ComponentTableSavedFilters.Groups(), "Ungrouped (2)");
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Cost", "cost > 10", ""));
            ComponentTableSavedFilters.RemoveGroup("Ungrouped");
            Assert.AreEqual(1, ComponentTableSavedFilters.All().Count);
            Assert.IsNotNull(ComponentTableSavedFilters.RenameGroup("Ungrouped", "Default"));
            Assert.IsNotNull(ComponentTableSavedFilters.AddGroup("Ungrouped"));
            Assert.IsNull(ComponentTableSavedFilters.DuplicateGroup(""));
            Assert.AreEqual("cost > 10", ComponentTableSavedFilters.All().Single(entry => entry.Group == "Ungrouped (3)").Query);
            ComponentTableSavedFilters.RemoveGroup("Balance");
            CollectionAssert.DoesNotContain(ComponentTableSavedFilters.Groups(), "Balance");
            Undo.PerformUndo(); CollectionAssert.Contains(ComponentTableSavedFilters.Groups(), "Balance");
        }

        [UnityTest]
        public IEnumerator AddGroupAndContextActions_WorkWithoutAQuery_AndUngroupedIsAlwaysVisible()
        {
            Search.value = "";
            Click(window.rootVisualElement.Q<Button>("showSavedFilters"));
            yield return WaitFor(() => GroupRow("")?.worldBound.height > 0);
            Assert.AreEqual("Add", window.rootVisualElement.Q<Button>("saveCurrentFilter").text);
            Assert.IsFalse(window.rootVisualElement.Q<Button>("saveCurrentFilter").enabledSelf);
            var add = window.rootVisualElement.Q<Button>("addSavedFilterGroup");
            Assert.AreEqual("Add Group", add.text); Assert.IsTrue(add.enabledSelf);
            var pane = window.rootVisualElement.Q("savedFiltersPane");
            Assert.LessOrEqual(add.worldBound.xMax, pane.worldBound.xMax);
            Assert.GreaterOrEqual(add.worldBound.xMin, window.rootVisualElement.Q<Button>("saveCurrentFilter").worldBound.xMax);
            var defaultMenu = Menu(GroupRow("")).MenuItems().OfType<DropdownMenuAction>().ToList();
            Assert.IsFalse(defaultMenu.Any(action => action.name.StartsWith("Delete") || action.name.StartsWith("Rename")));
            Assert.IsTrue(defaultMenu.Any(action => action.name == "Duplicate group"));
            Click(add);
            yield return WaitFor(() => window.rootVisualElement.Q<Button>("confirmSavedFilter").worldBound.height > 0);
            Assert.AreEqual("Add", window.rootVisualElement.Q<Button>("confirmSavedFilter").text);
            Assert.IsTrue(window.rootVisualElement.Q<TextField>("savedFilterGroup").parent.ClassListContains("acmp-hidden"));
            window.rootVisualElement.Q<TextField>("savedFilterName").value = "Balance";
            Click(window.rootVisualElement.Q<Button>("confirmSavedFilter"));
            Assert.IsEmpty(ComponentTableSavedFilters.All()); Assert.AreEqual("", Search.value);
            yield return WaitFor(() => GroupRow("Balance")?.worldBound.height > 0);
            Menu(GroupRow("Balance")).MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Duplicate group").Execute();
            yield return WaitFor(() => GroupRow("Balance (2)")?.worldBound.height > 0);
            Menu(GroupRow("Balance (2)")).MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Delete group").Execute();
            CollectionAssert.DoesNotContain(ComponentTableSavedFilters.Groups(), "Balance (2)");
            History("Undo");
            yield return WaitFor(() => GroupRow("Balance (2)")?.worldBound.height > 0);
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Cost", folder + " cost > 10", "Balance"));
            yield return WaitFor(() => Row("Cost")?.worldBound.height > 0);
            var filterMenu = RowMenu("Cost").MenuItems().OfType<DropdownMenuAction>().ToList();
            Assert.IsFalse(filterMenu.Any(action => action.name == "Apply filter"));
            filterMenu.Single(action => action.name == "Duplicate filter").Execute();
            yield return WaitFor(() => Row("Cost (2)")?.worldBound.height > 0);
            Assert.AreEqual("", Search.value);
            Menu(GroupRow("Balance")).MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Delete group and filters").Execute();
            Assert.IsEmpty(ComponentTableSavedFilters.All());
            yield return WaitFor(() => GroupRow("")?.worldBound.height > 0);
            window.CreateGUI();
            yield return WaitFor(() => GroupRow("")?.worldBound.height > 0);
            Assert.AreEqual("", Search.value);
        }

        [Test]
        public void LegacyTypeSpecificFiltersArePreservedAsGlobalUngroupedEntries()
        {
            EditorPrefs.SetString(ComponentTableSavedFilters.PreferenceKey,
                "{\"Filters\":[{\"Id\":\"legacy\",\"Name\":\"Damage\",\"Query\":\"cost > 10\",\"ScriptGuid\":\"old-script\",\"ContainerPath\":\"_components\"}]}");
            var entry = ComponentTableSavedFilters.All().Single();
            Assert.AreEqual("legacy", entry.Id); Assert.AreEqual("", entry.Group); Assert.AreEqual("cost > 10", entry.Query);
            Assert.IsNull(ComponentTableSavedFilters.Save(entry.Id, entry.Name, entry.Query, "Balance"));
            Assert.AreEqual("Balance", ComponentTableSavedFilters.All().Single().Group);
        }

        [UnityTest]
        public IEnumerator SaveApplyUpdateRenameDelete_UsesExistingSearch_AndKeepsTheCurrentQueryDuringManagement()
        {
            yield return WaitFor(() => Table.itemsSource.Count == 3);
            Search.value = folder + " cost >= 20";
            Click(window.rootVisualElement.Q<Button>("showSavedFilters"));
            yield return WaitFor(() => window.rootVisualElement.Q<Button>("saveCurrentFilter").worldBound.height > 0);
            Click(window.rootVisualElement.Q<Button>("saveCurrentFilter"));
            yield return WaitFor(() => window.rootVisualElement.Q<Button>("confirmSavedFilter").worldBound.height > 0);
            var groupPicker = window.rootVisualElement.Q<ToolbarMenu>("savedFilterGroupMenu");
            Assert.GreaterOrEqual(groupPicker.worldBound.width, 22);
            Assert.LessOrEqual(groupPicker.worldBound.xMax, window.rootVisualElement.Q("savedFiltersPane").worldBound.xMax);
            Assert.LessOrEqual(window.rootVisualElement.Q<TextField>("savedFilterGroup").worldBound.xMax, groupPicker.worldBound.xMin);
            window.rootVisualElement.Q<TextField>("savedFilterName").value = "Дорогие";
            Click(window.rootVisualElement.Q<Button>("confirmSavedFilter"));
            Assert.AreEqual(1, ComponentTableSavedFilters.All().Count);
            Assert.AreEqual(2, Table.itemsSource.Count);
            Search.value = folder;
            yield return WaitFor(() => Row("Дорогие")?.worldBound.height > 0);
            ClickRow(Row("Дорогие"));
            Assert.AreEqual(folder + " cost >= 20", Search.value);
            CollectionAssert.AreEquivalent(new Object[] { assets[1], assets[2] }, Table.itemsSource);
            Assert.IsTrue(window.rootVisualElement.Q("filterCompletion").ClassListContains("acmp-hidden"));
            Search.value = folder + " cost >= 30";
            RowMenu("Дорогие").MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Update from current filter").Execute();
            Assert.AreEqual(folder + " cost >= 30", ComponentTableSavedFilters.All().Single().Query);
            Search.value = folder;
            yield return WaitFor(() => Row("Дорогие")?.worldBound.height > 0);
            RowMenu("Дорогие").MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Rename…").Execute();
            yield return WaitFor(() => window.rootVisualElement.Q("savedFilterEditor").resolvedStyle.display != DisplayStyle.None
                && window.rootVisualElement.Q<Button>("confirmSavedFilter").worldBound.height > 0);
            Assert.IsTrue(window.rootVisualElement.Q<TextField>("savedFilterGroup").parent.ClassListContains("acmp-hidden"), "Rename only edits the name.");
            window.rootVisualElement.Q<TextField>("savedFilterName").value = "Very expensive";
            Click(window.rootVisualElement.Q<Button>("confirmSavedFilter"));
            Assert.AreEqual(folder, Search.value, "Renaming must not apply or change the filter.");
            yield return WaitFor(() => Row("Very expensive")?.worldBound.height > 0);
            ClickRow(Row("Very expensive"));
            CollectionAssert.AreEquivalent(new Object[] { assets[2] }, Table.itemsSource);
            RowMenu("Very expensive").MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Delete").Execute();
            Assert.AreEqual(folder + " cost >= 30", Search.value, "Deleting keeps the current query so it can be saved again.");
            Assert.AreEqual(0, ComponentTableSavedFilters.All().Count);
            Assert.IsFalse(window.rootVisualElement.Q("savedFiltersEmpty").ClassListContains("acmp-hidden"));
            Click(window.rootVisualElement.Q<Button>("allAssetsFilter"));
            Assert.AreEqual("", Search.value);
            Assert.IsTrue(Table.itemsSource.Cast<Object>().Contains(assets[0]));
        }

        [UnityTest]
        public IEnumerator SavedFiltersSurviveReopening_AndRemainAvailableForEveryAssetType()
        {
            yield return null;
            Search.value = folder + " cost >= 20";
            var saveMenu = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:File");
            saveMenu.menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Save current filter…").Execute();
            yield return WaitFor(() => window.rootVisualElement.Q<Button>("confirmSavedFilter").worldBound.height > 0);
            window.rootVisualElement.Q<TextField>("savedFilterName").value = "Expensive";
            window.rootVisualElement.Q<TextField>("savedFilterGroup").value = "Balance";
            Click(window.rootVisualElement.Q<Button>("confirmSavedFilter"));
            window.CreateGUI();
            Assert.AreEqual(folder + " cost >= 20", Search.value);
            Assert.AreEqual(1, ComponentTableSavedFilters.All().Count);
            Assert.IsTrue(window.rootVisualElement.Q<Button>("showSavedFilters").ClassListContains("acmp-inspector-open"));
            window.Close(); window = null; OpenTable();
            Assert.AreEqual(1, ComponentTableSavedFilters.All().Count);
            Assert.IsTrue(window.rootVisualElement.Q<Button>("showSavedFilters").ClassListContains("acmp-inspector-open"));
            var type = window.rootVisualElement.Q<PopupField<MonoScript>>("assetType");
            type.value = MonoScript.FromScriptableObject(basic);
            Assert.AreEqual("", Search.value);
            yield return WaitFor(() => Row("Expensive")?.worldBound.height > 0);
            ClickRow(Row("Expensive"));
            Assert.AreEqual(folder + " cost >= 20", Search.value);
            CollectionAssert.AreEquivalent(new Object[] { basic }, Table.itemsSource);
            type.value = MonoScript.FromScriptableObject(assets[0]);
            yield return WaitFor(() => Row("Expensive")?.worldBound.height > 0);
            Filters.SetSelectionById(new[] { (Row("Expensive").userData as ComponentsTableWindow.SavedFilterNode).Id });
            Assert.AreEqual(folder + " cost >= 20", Search.value);
            CollectionAssert.AreEquivalent(new Object[] { assets[1], assets[2] }, Table.itemsSource);
            Click(window.rootVisualElement.Q<Button>("showSavedFilters"));
            Assert.IsFalse(EditorPrefs.GetBool(ComponentsTableWindow.SavedFiltersVisibilityPreferenceKey));
            window.Close(); window = null; OpenTable();
            Assert.IsFalse(window.rootVisualElement.Q<Button>("showSavedFilters").ClassListContains("acmp-inspector-open"));
        }

        [UnityTest]
        public IEnumerator GroupsCollapseSurvivesRefresh_AndMovingOrRenamingDoesNotApplyAQuery()
        {
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Cost", folder + " cost >= 20", "Balance"));
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Low cost", folder + " cost < 20", "Validation"));
            Click(window.rootVisualElement.Q<Button>("showSavedFilters"));
            yield return WaitFor(() => Row("Cost")?.worldBound.height > 0);
            var group = GroupRow("Validation").userData as ComponentsTableWindow.SavedFilterNode;
            Filters.CollapseItem(group.Id, false);
            Search.value = folder + " cost >= 30";
            var query = Search.value;
            RowMenu("Cost").MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Move to group/Ungrouped").Execute();
            Assert.AreEqual(query, Search.value);
            Assert.AreEqual("", ComponentTableSavedFilters.All().Single(entry => entry.Name == "Cost").Group);
            window.CreateGUI();
            yield return WaitFor(() => GroupRow("Validation")?.worldBound.height > 0);
            group = GroupRow("Validation").userData as ComponentsTableWindow.SavedFilterNode;
            Assert.IsFalse(Filters.IsExpanded(group.Id));
            Menu(GroupRow("Validation")).MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Rename group…").Execute();
            yield return WaitFor(() => window.rootVisualElement.Q<Button>("confirmSavedFilter").worldBound.height > 0);
            window.rootVisualElement.Q<TextField>("savedFilterName").value = "Checks";
            Click(window.rootVisualElement.Q<Button>("confirmSavedFilter"));
            Assert.AreEqual(query, Search.value);
            CollectionAssert.AreEqual(new[] { "Balance", "Checks" }, ComponentTableSavedFilters.Groups());
            yield return WaitFor(() => Row("Cost")?.worldBound.height > 0);
            RowMenu("Cost").MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Move to group/Checks").Execute();
            Assert.AreEqual(2, ComponentTableSavedFilters.All().Count(entry => entry.Group == "Checks"));
            Assert.AreEqual(query, Search.value);
        }

        [UnityTest]
        public IEnumerator RailsAreIndependent_ThemesStayReadable_AndCancelPreservesSelection()
        {
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Cost", folder + " cost >= 20", "Balance"));
            Click(window.rootVisualElement.Q<Button>("showSavedFilters"));
            foreach (var choice in ComponentsTableThemes.Choices)
            {
                ComponentsTableThemes.Set(choice.Id);
                yield return WaitFor(() => Row("Cost")?.worldBound.height > 0);
                var pane = window.rootVisualElement.Q("savedFiltersPane");
                var grid = window.rootVisualElement.Q(className: "acmp-table-grid");
                Assert.LessOrEqual(pane.worldBound.xMax, grid.worldBound.xMin + 1);
                Assert.GreaterOrEqual(pane.worldBound.width, 180);
                Assert.IsTrue(window.rootVisualElement.customStyle.TryGetValue(new CustomStyleProperty<Color>("--acmp-list-text"), out var foreground));
                Assert.AreEqual(foreground, Row("Cost").Q<Label>(className: "acmp-saved-filter-name").resolvedStyle.color);
                Assert.IsTrue(window.rootVisualElement.customStyle.TryGetValue(new CustomStyleProperty<Color>("--acmp-panel"), out var background));
                Assert.AreEqual(background, Filters.resolvedStyle.backgroundColor);
                Assert.AreEqual(background, Filters.Query(className: "unity-collection-view__item").ToList().First(item => item.Contains(GroupRow("Balance"))).resolvedStyle.backgroundColor);
                Assert.LessOrEqual(window.rootVisualElement.Q<Button>("saveCurrentFilter").worldBound.xMax, pane.worldBound.xMax);
            }
            Click(window.rootVisualElement.Q<Button>("showInspector"));
            yield return WaitFor(() => window.rootVisualElement.Q("inspectorPane").worldBound.width > 0);
            Click(window.rootVisualElement.Q<Button>("showSavedFilters"));
            Assert.IsTrue(window.rootVisualElement.Q<Button>("showInspector").ClassListContains("acmp-inspector-open"));
            Click(window.rootVisualElement.Q<Button>("showSavedFilters"));
            Assert.IsTrue(window.rootVisualElement.Q<Button>("showInspector").ClassListContains("acmp-inspector-open"));
            Table.SetSelection(0);
            Click(window.rootVisualElement.Q<Button>("saveCurrentFilter"));
            yield return null;
            var name = window.rootVisualElement.Q<TextField>("savedFilterName");
            using (var escape = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = KeyCode.Escape })) name.SendEvent(escape);
            Assert.IsTrue(window.rootVisualElement.Q("savedFilterEditor").ClassListContains("acmp-hidden"));
            CollectionAssert.AreEquivalent(new Object[] { assets[0] }, Table.selectedItems);
            Assert.AreEqual(1, ComponentTableSavedFilters.All().Count);
        }

        [UnityTest]
        public IEnumerator DragMovesBetweenGroups_ExpandsCollapsedTargets_AndPreservesTheCurrentQuery()
        {
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Cost", folder + " cost >= 20", "Balance"));
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Low cost", folder + " cost < 20", "Validation"));
            Click(window.rootVisualElement.Q<Button>("showSavedFilters"));
            yield return WaitFor(() => Row("Cost")?.worldBound.height > 0);
            Search.value = folder + " cost >= 30"; var query = Search.value;
            var target = GroupRow("Validation"); var group = target.userData as ComponentsTableWindow.SavedFilterNode;
            ClickRow(target);
            Assert.IsFalse(Filters.IsExpanded(group.Id), "The group name collapses the group.");
            yield return null;
            target = GroupRow("Validation");
            BeginDrag(Row("Cost"), target.worldBound.center);
            Assert.AreEqual(query, Search.value, "Starting a drag must not apply the dragged filter.");
            Assert.IsTrue(target.ClassListContains("acmp-saved-filter-drop-target"));
            yield return WaitFor(() => Filters.IsExpanded(group.Id));
            EndDrag(target.worldBound.center);
            Assert.AreEqual("Validation", ComponentTableSavedFilters.All().Single(entry => entry.Name == "Cost").Group);
            Assert.AreEqual(query, Search.value);
            yield return WaitFor(() => Row("Cost")?.worldBound.height > 0);
            BeginDrag(Row("Cost"), window.rootVisualElement.Q<Button>("allAssetsFilter").worldBound.center);
            EndDrag(window.rootVisualElement.Q<Button>("allAssetsFilter").worldBound.center);
            Assert.AreEqual("", ComponentTableSavedFilters.All().Single(entry => entry.Name == "Cost").Group);
            Assert.AreEqual(query, Search.value);
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Cost", folder + " cost < 10", "Validation"));
            yield return WaitFor(() => Row("Cost", "")?.worldBound.height > 0);
            target = GroupRow("Validation");
            BeginDrag(Row("Cost", ""), target.worldBound.center);
            Assert.IsTrue(target.ClassListContains("acmp-saved-filter-drop-target"), "Name conflicts must not block a move.");
            EndDrag(target.worldBound.center);
            var moved = ComponentTableSavedFilters.All().Single(entry => entry.Query == folder + " cost >= 20");
            Assert.AreEqual("Cost (2)", moved.Name); Assert.AreEqual("Validation", moved.Group);
            History("Undo");
            moved = ComponentTableSavedFilters.All().Single(entry => entry.Id == moved.Id);
            Assert.AreEqual("Cost", moved.Name); Assert.AreEqual("", moved.Group);
            yield return WaitFor(() => Row("Cost", "")?.worldBound.height > 0);
            History("Redo");
            yield return WaitFor(() => Row("Cost (2)", "Validation")?.worldBound.height > 0);
            target = GroupRow("Balance");
            Assert.AreEqual(0, (target.userData as ComponentsTableWindow.SavedFilterNode).Count, "The empty source group stays available.");
            var before = EditorPrefs.GetString(ComponentTableSavedFilters.PreferenceKey);
            BeginDrag(Row("Cost (2)", "Validation"), target.worldBound.center);
            Assert.IsTrue(target.ClassListContains("acmp-saved-filter-drop-target"), "Empty groups accept drops.");
            var focused = Filters.panel.focusController.focusedElement as VisualElement;
            Assert.IsTrue(focused != null && (focused == Filters || Filters.Contains(focused)), "Dragging focuses the list so Escape reaches the window.");
            using (var escape = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = KeyCode.Escape })) focused.SendEvent(escape);
            Assert.IsFalse(target.ClassListContains("acmp-saved-filter-drop-target"));
            EndDrag(target.worldBound.center);
            Assert.IsNull(window.rootVisualElement.Q(className: "acmp-saved-filter-drag-label"));
            Assert.AreEqual(before, EditorPrefs.GetString(ComponentTableSavedFilters.PreferenceKey), "Escape cancels a valid move before release.");
            BeginDrag(Row("Cost (2)", "Validation"), target.worldBound.center);
            EndDrag(target.worldBound.center);
            Assert.AreEqual("Balance", ComponentTableSavedFilters.All().Single(entry => entry.Id == moved.Id).Group);
            Assert.AreEqual(query, Search.value);
        }

        [UnityTest]
        public IEnumerator LastFilterDeletion_KeepsAnEmptyGroupVisible_AfterReopening_AndUndoRestoresItsRow()
        {
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Cost", folder + " cost >= 20", "Balance"));
            Click(window.rootVisualElement.Q<Button>("showSavedFilters"));
            yield return WaitFor(() => Row("Cost")?.worldBound.height > 0);
            RowMenu("Cost").MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Delete").Execute();
            yield return WaitFor(() => GroupRow("Balance")?.worldBound.height > 0);
            Assert.IsEmpty(ComponentTableSavedFilters.All());
            Assert.AreEqual(0, (GroupRow("Balance").userData as ComponentsTableWindow.SavedFilterNode).Count);
            Assert.IsTrue(window.rootVisualElement.Q("savedFiltersEmpty").ClassListContains("acmp-hidden"));
            window.Close(); window = null; OpenTable();
            yield return WaitFor(() => GroupRow("Balance")?.worldBound.height > 0);
            History("Undo");
            yield return WaitFor(() => Row("Cost")?.worldBound.height > 0);
            Assert.AreEqual(folder, Search.value);
        }

        private void History(string action) => window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Edit")
            .menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == action).Execute();

        [UnityTest]
        public IEnumerator PanelCanGrowBeyondPreviousMaximum_AndClearSearchDoesNotRefocusOrShowSuggestions()
        {
            Assert.IsNull(ComponentTableSavedFilters.Save(null, "Cost", folder + " cost >= 20", "Balance"));
            Click(window.rootVisualElement.Q<Button>("showSavedFilters"));
            yield return WaitFor(() => Row("Cost")?.worldBound.height > 0);
            var split = window.rootVisualElement.Q<TwoPaneSplitView>("savedFiltersSplit");
            var divider = split.Q(className: "unity-two-pane-split-view__dragline-anchor");
            Assert.IsNotNull(divider);
            var start = divider.worldBound.center; var end = start + new Vector2(300, 0);
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = start })) divider.SendEvent(down);
            using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, button = 0, mousePosition = end })) divider.SendEvent(move);
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = end })) divider.SendEvent(up);
            yield return WaitFor(() => window.rootVisualElement.Q("savedFiltersPane").worldBound.width > 480);
            Assert.AreEqual(32, Row("Cost").worldBound.height);
            var input = Search.Q("unity-text-input"); input.Focus(); Search.value = folder + " co";
            yield return null;
            var selection = input as ITextSelection ?? input.Q<TextElement>()?.selection;
            if (selection != null) selection.selectIndex = selection.cursorIndex = Search.value.Length;
            using (var right = KeyUpEvent.GetPooled(new Event { type = EventType.KeyUp, keyCode = KeyCode.RightArrow })) input.SendEvent(right);
            yield return WaitFor(() => !window.rootVisualElement.Q("filterCompletion").ClassListContains("acmp-hidden"));
            var cancel = Search.Q<Button>(className: "unity-search-field-base__cancel-button"); Assert.IsNotNull(cancel);
            ClickRow(cancel);
            yield return null; yield return null;
            Assert.AreEqual("", Search.value);
            Assert.IsTrue(window.rootVisualElement.Q("filterCompletion").ClassListContains("acmp-hidden"));
            var focused = Search.panel.focusController.focusedElement as VisualElement;
            Assert.IsFalse(focused != null && (focused == Search || Search.Contains(focused)), "Clearing must not reactivate the search input.");
            Assert.IsTrue(Table.itemsSource.Cast<Object>().Contains(assets[0]));
            var editable = input.Q<TextElement>() ?? input;
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = editable.worldBound.center })) editable.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = editable.worldBound.center })) editable.SendEvent(up);
            yield return WaitFor(() => !window.rootVisualElement.Q("filterCompletion").ClassListContains("acmp-hidden"));
        }

        private void BeginDrag(VisualElement row, Vector2 destination)
        {
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = row.worldBound.center })) row.SendEvent(down);
            using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, button = 0, mousePosition = destination })) window.rootVisualElement.Q("savedFiltersPane").SendEvent(move);
        }

        private void EndDrag(Vector2 destination)
        {
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = destination })) window.rootVisualElement.Q("savedFiltersPane").SendEvent(up);
        }

        private VisualElement Row(string name, string group = null) => Filters.Query<VisualElement>(className: "acmp-saved-filter-row").ToList()
            .FirstOrDefault(row => row.userData is ComponentsTableWindow.SavedFilterNode node && node.Entry?.Name == name && (group == null || node.Group == group));

        private VisualElement GroupRow(string name) => Filters.Query<VisualElement>(className: "acmp-saved-filter-row").ToList()
            .FirstOrDefault(row => row.userData is ComponentsTableWindow.SavedFilterNode node && node.Entry == null && node.Group == name);

        private DropdownMenu RowMenu(string name) => Menu(Row(name));

        private static DropdownMenu Menu(VisualElement row)
        {
            var menu = new DropdownMenu();
            using (var trigger = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 1, mousePosition = row.worldBound.center }))
            using (var populate = ContextualMenuPopulateEvent.GetPooled(trigger, menu, row, null)) row.SendEvent(populate);
            return menu;
        }

        private static void ClickRow(VisualElement row)
        {
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = row.worldBound.center })) row.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = row.worldBound.center })) row.SendEvent(up);
        }

        private static void Click(Button button)
        {
            using (var down = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(down);
            using (var up = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(up);
        }

        private static IEnumerator WaitFor(Func<bool> condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            var until = EditorApplication.timeSinceStartup + 5;
            while (!condition() && EditorApplication.timeSinceStartup < until) yield return null;
            Assert.IsTrue(condition(), "Timed out waiting for saved filter UI at line " + line);
        }
    }
}
