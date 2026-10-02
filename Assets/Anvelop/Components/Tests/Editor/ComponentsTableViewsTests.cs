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
    public sealed class ComponentsTableViewsTests
    {
        private ComponentsTableWindow window;
        private EditorWindow columnPopup;
        private string folder, previous;
        private bool hadPreference, hadVisibility, previousVisibility, hadWidth;
        private int previousWidth;
        private WeaponAsset[] weapons;
        private ComponentsBasicAsset basic;
        private ToolbarSearchField Search => window.rootVisualElement.Q<ToolbarSearchField>("assetFilter");
        private MultiColumnListView Table => window.rootVisualElement.Q<MultiColumnListView>("assetTable");
        private Button[] Tabs => window.rootVisualElement.Query<Button>(className: "acmp-view-tab").ToList().ToArray();

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics.");
            hadPreference = EditorPrefs.HasKey(ComponentsTableWindow.ViewsPreferenceKey);
            previous = EditorPrefs.GetString(ComponentsTableWindow.ViewsPreferenceKey);
            hadVisibility = EditorPrefs.HasKey(ComponentsTableWindow.ViewsVisibilityPreferenceKey);
            previousVisibility = EditorPrefs.GetBool(ComponentsTableWindow.ViewsVisibilityPreferenceKey, true);
            hadWidth = EditorPrefs.HasKey(ComponentsTableWindow.ViewTabWidthPreferenceKey);
            previousWidth = EditorPrefs.GetInt(ComponentsTableWindow.ViewTabWidthPreferenceKey);
            EditorPrefs.DeleteKey(ComponentsTableWindow.ViewsPreferenceKey);
            EditorPrefs.SetBool(ComponentsTableWindow.ViewsVisibilityPreferenceKey, true);
            var name = "TableViewsTest_" + Guid.NewGuid().ToString("N"); folder = "Assets/" + name;
            AssetDatabase.CreateFolder("Assets", name);
            weapons = Enumerable.Range(0, 60).Select(index =>
            {
                var asset = ScriptableObject.CreateInstance<WeaponAsset>();
                asset.Components.Add<Cost>().Amount = index; asset.Components.Add<TitleLocalization>().Key = "Title " + index;
                AssetDatabase.CreateAsset(asset, folder + "/Weapon " + index + ".asset"); return asset;
            }).ToArray();
            basic = ScriptableObject.CreateInstance<ComponentsBasicAsset>(); basic.Components.Add<Cost>().Amount = 99;
            AssetDatabase.CreateAsset(basic, folder + "/Basic.asset");
            ComponentsTableWindow.OpenFor(new Object[] { weapons[0] }, "_components");
            window = EditorWindow.GetWindow<ComponentsTableWindow>(); window.position = new Rect(80, 80, 1000, 500);
        }

        [TearDown]
        public void TearDown()
        {
            if (columnPopup != null) columnPopup.Close();
            if (window != null) window.Close();
            if (hadPreference) EditorPrefs.SetString(ComponentsTableWindow.ViewsPreferenceKey, previous); else EditorPrefs.DeleteKey(ComponentsTableWindow.ViewsPreferenceKey);
            if (hadVisibility) EditorPrefs.SetBool(ComponentsTableWindow.ViewsVisibilityPreferenceKey, previousVisibility); else EditorPrefs.DeleteKey(ComponentsTableWindow.ViewsVisibilityPreferenceKey);
            if (hadWidth) EditorPrefs.SetInt(ComponentsTableWindow.ViewTabWidthPreferenceKey, previousWidth); else EditorPrefs.DeleteKey(ComponentsTableWindow.ViewTabWidthPreferenceKey);
            if (folder != null) AssetDatabase.DeleteAsset(folder);
        }

        [UnityTest]
        public IEnumerator TabsRestoreIndependentTypesFiltersColumnsSortingAndScroll_AfterSwitchingAndReopening()
        {
            yield return WaitFor(() => Tabs.Length == 1 && Table.columns.Count > 2);
            var cost = typeof(Cost).FullName + ":_amount"; var title = typeof(TitleLocalization).FullName + ":_key";
            Search.value = folder + " cost >= 20";
            Table.columns.First(column => column.name == cost).width = 320;
            foreach (var column in Table.columns.Where(column => column.name != "asset" && column.name != cost)) column.visible = false;
            yield return WaitFor(() => HeaderButton("pin:" + cost) != null);
            if (!HeaderButton("pin:" + cost).ClassListContains("acmp-column-pinned"))
                Click(HeaderButton("pin:" + cost));
            yield return WaitFor(() => window.rootVisualElement.Q<Button>("pin:" + cost).ClassListContains("acmp-column-pinned"));
            yield return WaitFor(() => HeaderButton("sort:" + cost) != null);
            Click(HeaderButton("sort:" + cost)); yield return null;
            Click(HeaderButton("sort:" + cost));
            yield return WaitFor(() => window.rootVisualElement.Q<Button>("sort:" + cost).text == "↓");
            var firstId = Tabs[0].name;
            var scroll = Table.Q<ScrollView>();
            yield return WaitFor(() => scroll.verticalScroller.highValue > 84);
            scroll.scrollOffset = new Vector2(0, 84);
            Click(window.rootVisualElement.Q<Button>("addTableView"));
            yield return WaitFor(() => Tabs.Length == 2);
            var secondId = Tabs.Single(tab => tab.name != firstId).name;
            window.rootVisualElement.Q<PopupField<MonoScript>>("assetType").value = MonoScript.FromScriptableObject(basic);
            Search.value = folder + " cost = 99";
            Table.columns.First(column => column.name == cost).width = 220;
            yield return WaitFor(() => Table.itemsSource.Count == 1 && (Object)Table.itemsSource[0] == basic);
            Pick(window.rootVisualElement.Q<Button>(firstId));
            yield return WaitFor(() => Search.value == folder + " cost >= 20" && Table.itemsSource.Count == 40);
            Assert.AreEqual(MonoScript.FromScriptableObject(weapons[0]), window.rootVisualElement.Q<PopupField<MonoScript>>("assetType").value);
            Assert.AreEqual(320, Table.columns.First(column => column.name == cost).width.value);
            Assert.IsFalse(Table.columns.First(column => column.name == title).visible);
            yield return WaitFor(() => window.rootVisualElement.Q<Button>("pin:" + cost).ClassListContains("acmp-column-pinned"));
            Assert.AreEqual("↓", window.rootVisualElement.Q<Button>("sort:" + cost).text);
            Assert.AreEqual(weapons[59], Table.itemsSource[0]);
            yield return WaitFor(() => Mathf.Abs(Table.Q<ScrollView>().scrollOffset.y - 84) < 1);
            Pick(window.rootVisualElement.Q<Button>(secondId));
            yield return WaitFor(() => Search.value == folder + " cost = 99" && Table.itemsSource.Count == 1);
            Assert.AreEqual(220, Table.columns.First(column => column.name == cost).width.value);
            window.Close(); window = null;
            window = EditorWindow.GetWindow<ComponentsTableWindow>("Components Table"); window.position = new Rect(80, 80, 1000, 500);
            yield return WaitFor(() => Tabs.Length == 2 && Search.value == folder + " cost = 99");
            Assert.AreEqual(220, Table.columns.First(column => column.name == cost).width.value);
            Pick(window.rootVisualElement.Q<Button>(firstId));
            yield return WaitFor(() => Search.value == folder + " cost >= 20");
            Assert.AreEqual(320, Table.columns.First(column => column.name == cost).width.value);
        }

        [UnityTest]
        public IEnumerator TabMenusAndDragging_RenameDuplicateCloseAndPersistOrder_WithoutChangingTheQuery()
        {
            yield return WaitFor(() => Tabs[0].worldBound.height > 0);
            Search.value = folder;
            var firstId = Tabs[0].name;
            Menu(Tabs[0], "Rename…");
            yield return WaitFor(() => window.rootVisualElement.Q<TextField>("renameTableView")?.worldBound.height > 0);
            var rename = window.rootVisualElement.Q<TextField>("renameTableView"); rename.value = "Balance";
            using (var enter = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = KeyCode.Return })) rename.SendEvent(enter);
            Assert.AreEqual("Balance", Tabs[0].text);
            Menu(Tabs[0], "Duplicate");
            yield return WaitFor(() => Tabs.Length == 2 && Tabs[1].worldBound.height > 0);
            Assert.AreEqual("Balance (2)", Tabs[1].text); Assert.AreEqual(folder, Search.value);
            var secondId = Tabs[1].name;
            var strip = window.rootVisualElement.Q<ScrollView>("tableViewTabs");
            var destination = Tabs[0].worldBound.position + new Vector2(4, 10);
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = Tabs[1].worldBound.center })) Tabs[1].SendEvent(down);
            using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, button = 0, mousePosition = destination })) strip.SendEvent(move);
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = destination })) strip.SendEvent(up);
            Assert.AreEqual(secondId, Tabs[0].name); Assert.AreEqual(folder, Search.value);
            window.CreateGUI(); yield return WaitFor(() => Tabs[0].worldBound.height > 0);
            Assert.AreEqual(secondId, Tabs[0].name);
            var bar = window.rootVisualElement.Q("tableViews");
            Assert.AreEqual(26, bar.worldBound.height);
            Assert.LessOrEqual(bar.worldBound.yMax, window.rootVisualElement.Q("tableToolbar").worldBound.yMin);
            var toggle = window.rootVisualElement.Q<Button>("toggleTableViews");
            var toolbar = window.rootVisualElement.Q("tableToolbar");
            Assert.AreEqual(bar.worldBound.yMin, toggle.worldBound.yMin);
            Assert.AreEqual(toolbar.worldBound.yMax, toggle.worldBound.yMax);
            Assert.LessOrEqual(toggle.worldBound.xMax, Search.worldBound.xMin);
            Assert.AreEqual(window.rootVisualElement.Q<Button>("showSavedFilters").worldBound.width, toggle.worldBound.width);
            Click(toggle);
            Assert.IsTrue(bar.ClassListContains("acmp-hidden"));
            Assert.IsFalse(EditorPrefs.GetBool(ComponentsTableWindow.ViewsVisibilityPreferenceKey));
            yield return WaitFor(() => Mathf.Abs(toggle.worldBound.height - toolbar.worldBound.height) < 1);
            Click(toggle);
            yield return WaitFor(() => !bar.ClassListContains("acmp-hidden") && toggle.worldBound.height > toolbar.worldBound.height);
            Click(toggle);
            var menu = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Tabs");
            menu.menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Tab width…").Execute();
            IntegerField width = null; EditorWindow popup = null;
            yield return WaitFor(() =>
            {
                popup = Resources.FindObjectsOfTypeAll<EditorWindow>().FirstOrDefault(item => item.rootVisualElement.Q<IntegerField>("viewTabWidth") != null);
                width = popup?.rootVisualElement.Q<IntegerField>("viewTabWidth"); return width?.worldBound.height > 0;
            });
            width.value = 220; Click(popup.rootVisualElement.Q<Button>("applyTabWidth"));
            Assert.AreEqual(220, EditorPrefs.GetInt(ComponentsTableWindow.ViewTabWidthPreferenceKey));
            menu.menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Show tab bar").Execute();
            yield return WaitFor(() => bar.worldBound.height > 0 && !bar.ClassListContains("acmp-hidden"));
            yield return WaitFor(() => Mathf.Abs(Tabs[0].worldBound.width - 220) < 1);
            Assert.GreaterOrEqual(window.rootVisualElement.Q<Button>("addTableView").worldBound.xMin, Tabs.Last().worldBound.xMax);
            Click(Tabs[0].Q<Button>(className: "acmp-view-close"));
            yield return WaitFor(() => Tabs.Length == 1);
            Assert.AreEqual(firstId, Tabs[0].name); Assert.AreEqual(folder, Search.value);
        }

        [UnityTest]
        public IEnumerator LastTabCannotBeClosed_FromTheButtonMenusOrKeyboard()
        {
            yield return WaitFor(() => Tabs.Length == 1 && Tabs[0].worldBound.height > 0);
            Search.value = folder;
            var close = Tabs[0].Q<Button>(className: "acmp-view-close");
            Assert.IsFalse(close.enabledSelf); Click(close);
            var command = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Tabs").menu.MenuItems()
                .OfType<DropdownMenuAction>().Single(action => action.name == "Close tab");
            command.UpdateActionStatus(null); Assert.AreEqual(DropdownMenuAction.Status.Disabled, command.status);
            command.Execute();
            var menu = new DropdownMenu();
            using (var trigger = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 1, mousePosition = Tabs[0].worldBound.center }))
            using (var populate = ContextualMenuPopulateEvent.GetPooled(trigger, menu, Tabs[0], null)) Tabs[0].SendEvent(populate);
            var action = menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Close");
            action.UpdateActionStatus(null); Assert.AreEqual(DropdownMenuAction.Status.Disabled, action.status); action.Execute();
            using (var key = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = KeyCode.W, modifiers = EventModifiers.Command })) Table.SendEvent(key);
            using (var middle = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 2, mousePosition = Tabs[0].worldBound.center })) Tabs[0].SendEvent(middle);
            yield return null;
            Assert.IsTrue(window != null); Assert.AreEqual(1, Tabs.Length); Assert.AreEqual(folder, Search.value);
            Click(window.rootVisualElement.Q<Button>("addTableView"));
            yield return WaitFor(() => Tabs.Length == 2);
            Assert.IsTrue(Tabs.All(tab => tab.Q<Button>(className: "acmp-view-close").enabledSelf));
        }

        [UnityTest]
        public IEnumerator ColumnPopup_StaysOpenForMultipleChanges_AndRestoresVisibilityAfterReopening()
        {
            yield return WaitFor(() => Table.columns.Count > 2 && Table.Q("header:asset")?.worldBound.height > 0);
            var header = Table.Q("header:asset"); var menu = new DropdownMenu();
            using (var trigger = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 1, mousePosition = header.worldBound.center }))
            using (var populate = ContextualMenuPopulateEvent.GetPooled(trigger, menu, header, null)) header.SendEvent(populate);
            Assert.IsEmpty(menu.MenuItems());
            yield return WaitFor(() =>
            {
                columnPopup = Resources.FindObjectsOfTypeAll<EditorWindow>().FirstOrDefault(item => item.rootVisualElement.name == "columnVisibilityPopup");
                return columnPopup?.rootVisualElement.Q<Toggle>()?.worldBound.height > 0;
            });
            var cost = typeof(Cost).FullName + ":_amount"; var title = typeof(TitleLocalization).FullName + ":_key";
            var costToggle = columnPopup.rootVisualElement.Q<Toggle>("columnVisibility:" + cost);
            var titleToggle = columnPopup.rootVisualElement.Q<Toggle>("columnVisibility:" + title);
            Click(costToggle);
            Assert.IsFalse(Table.columns.First(column => column.name == cost).visible);
            Assert.IsTrue(columnPopup != null);
            Click(titleToggle);
            Assert.IsFalse(Table.columns.First(column => column.name == title).visible);
            Assert.IsTrue(columnPopup != null);
            Click(costToggle); Assert.IsTrue(Table.columns.First(column => column.name == cost).visible);
            Click(columnPopup.rootVisualElement.Q<Button>("closeColumnVisibility")); columnPopup = null;
            window.Close(); window = EditorWindow.GetWindow<ComponentsTableWindow>("Components Table");
            yield return WaitFor(() => Table.columns.Any(column => column.name == title));
            Assert.IsTrue(Table.columns.First(column => column.name == cost).visible);
            Assert.IsFalse(Table.columns.First(column => column.name == title).visible);
        }

        private static void Menu(Button tab, string name)
        {
            var menu = new DropdownMenu();
            using (var trigger = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 1, mousePosition = tab.worldBound.center }))
            using (var populate = ContextualMenuPopulateEvent.GetPooled(trigger, menu, tab, null)) tab.SendEvent(populate);
            menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == name).Execute();
        }
        private Button HeaderButton(string name) => window.rootVisualElement.Query<Button>(name).ToList().FirstOrDefault(button =>
        {
            var picked = button.panel?.Pick(button.worldBound.center);
            return button.worldBound.height > 0 && (picked == button || picked != null && button.Contains(picked));
        });
        private static void Pick(Button tab)
        {
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = tab.worldBound.center })) tab.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = tab.worldBound.center })) tab.SendEvent(up);
        }
        private static void Click(VisualElement button)
        {
            using (var down = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(down);
            using (var up = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(up);
        }
        private static IEnumerator WaitFor(Func<bool> condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            var end = EditorApplication.timeSinceStartup + 5;
            while (!condition() && EditorApplication.timeSinceStartup < end) yield return null;
            Assert.IsTrue(condition(), "Timed out waiting for table views at line " + line);
        }
    }
}
