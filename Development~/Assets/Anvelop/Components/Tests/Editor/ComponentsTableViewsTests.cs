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
    public sealed class TableImageProbe : IComponent { public Sprite sprite; public Texture texture; }

    public sealed class ComponentsTableViewsTests
    {
        private ComponentsTableWindow window;
        private EditorWindow columnPopup;
        private string folder, previous;
        private bool hadPreference, hadVisibility, previousVisibility, hadWidth;
        private int previousWidth;
        private bool hadZoom, hadAlignment, hadTextureSize;
        private int previousZoom, previousAlignment, previousTextureSize;
        private bool hadTextureSlider, previousTextureSlider, hadZoomSlider, previousZoomSlider;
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
            hadZoom = EditorPrefs.HasKey(ComponentsTableWindow.TableZoomPreferenceKey); previousZoom = EditorPrefs.GetInt(ComponentsTableWindow.TableZoomPreferenceKey, 100);
            hadAlignment = EditorPrefs.HasKey(ComponentsTableWindow.CellAlignmentPreferenceKey); previousAlignment = EditorPrefs.GetInt(ComponentsTableWindow.CellAlignmentPreferenceKey);
            hadTextureSize = EditorPrefs.HasKey(ComponentsTableWindow.TextureSizePreferenceKey); previousTextureSize = EditorPrefs.GetInt(ComponentsTableWindow.TextureSizePreferenceKey, 100);
            hadTextureSlider = EditorPrefs.HasKey(ComponentsTableWindow.TextureSizeSliderPreferenceKey);
            previousTextureSlider = EditorPrefs.GetBool(ComponentsTableWindow.TextureSizeSliderPreferenceKey, true);
            EditorPrefs.DeleteKey(ComponentsTableWindow.TextureSizeSliderPreferenceKey);
            hadZoomSlider = EditorPrefs.HasKey(ComponentsTableWindow.TableZoomSliderPreferenceKey);
            previousZoomSlider = EditorPrefs.GetBool(ComponentsTableWindow.TableZoomSliderPreferenceKey, true);
            EditorPrefs.DeleteKey(ComponentsTableWindow.TableZoomSliderPreferenceKey);
            EditorPrefs.SetInt(ComponentsTableWindow.TableZoomPreferenceKey, 100); EditorPrefs.SetInt(ComponentsTableWindow.CellAlignmentPreferenceKey, 0);
            EditorPrefs.SetInt(ComponentsTableWindow.TextureSizePreferenceKey, 100);
            EditorPrefs.DeleteKey(ComponentsTableWindow.ViewsPreferenceKey);
            EditorPrefs.SetBool(ComponentsTableWindow.ViewsVisibilityPreferenceKey, true);
            var name = "TableViewsTest_" + Guid.NewGuid().ToString("N"); folder = "Assets/" + name;
            AssetDatabase.CreateFolder("Assets", name);
            weapons = Enumerable.Range(0, 60).Select(index =>
            {
                var asset = ScriptableObject.CreateInstance<WeaponAsset>();
                asset.ComponentsContainer.Add<Cost>().Amount = index; asset.ComponentsContainer.Add<TempTitleLocalization>().Value = "Title " + index;
                AssetDatabase.CreateAsset(asset, folder + "/Weapon " + index + ".asset"); return asset;
            }).ToArray();
            basic = ScriptableObject.CreateInstance<ComponentsBasicAsset>(); basic.Components.Add<Cost>().Amount = 99;
            AssetDatabase.CreateAsset(basic, folder + "/Basic.asset");
            ComponentsTableWindow.OpenFor(new Object[] { weapons[0] }, "_componentsContainer");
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
            if (hadZoom) EditorPrefs.SetInt(ComponentsTableWindow.TableZoomPreferenceKey, previousZoom); else EditorPrefs.DeleteKey(ComponentsTableWindow.TableZoomPreferenceKey);
            if (hadAlignment) EditorPrefs.SetInt(ComponentsTableWindow.CellAlignmentPreferenceKey, previousAlignment); else EditorPrefs.DeleteKey(ComponentsTableWindow.CellAlignmentPreferenceKey);
            if (hadTextureSize) EditorPrefs.SetInt(ComponentsTableWindow.TextureSizePreferenceKey, previousTextureSize); else EditorPrefs.DeleteKey(ComponentsTableWindow.TextureSizePreferenceKey);
            if (hadTextureSlider) EditorPrefs.SetBool(ComponentsTableWindow.TextureSizeSliderPreferenceKey, previousTextureSlider); else EditorPrefs.DeleteKey(ComponentsTableWindow.TextureSizeSliderPreferenceKey);
            if (hadZoomSlider) EditorPrefs.SetBool(ComponentsTableWindow.TableZoomSliderPreferenceKey, previousZoomSlider); else EditorPrefs.DeleteKey(ComponentsTableWindow.TableZoomSliderPreferenceKey);
            if (folder != null) AssetDatabase.DeleteAsset(folder);
        }

        [UnityTest]
        public IEnumerator Unpin_RestoresOriginalColumnOrder_ForSingleMultipleAndAllPins()
        {
            yield return WaitFor(() => Table.columns.Count == 3 && HeaderButton("pin:" + Table.columns.Last().name) != null);
            var original = DisplayColumnOrder();
            var last = original.Last(); var middle = original[1];
            Click(HeaderButton("pin:" + last));
            yield return WaitFor(() => HeaderButton("pin:" + last)?.ClassListContains("acmp-column-pinned") == true);
            yield return null; yield return null;
            CollectionAssert.AreEqual(new[] { "asset", last, middle }, DisplayColumnOrder());
            Click(HeaderButton("pin:" + last));
            yield return WaitFor(() => HeaderButton("pin:" + last)?.ClassListContains("acmp-column-pinned") == false);
            yield return null; yield return null;
            CollectionAssert.AreEqual(original, DisplayColumnOrder(), "Unpin must restore the component's original position.");
            Click(HeaderButton("pin:" + last));
            yield return WaitFor(() => HeaderButton("pin:" + last)?.ClassListContains("acmp-column-pinned") == true);
            Click(HeaderButton("pin:" + middle));
            yield return WaitFor(() => HeaderButton("pin:" + middle)?.ClassListContains("acmp-column-pinned") == true);
            Click(HeaderButton("pin:" + middle));
            yield return WaitFor(() => HeaderButton("pin:" + middle)?.ClassListContains("acmp-column-pinned") == false);
            yield return null; yield return null;
            CollectionAssert.AreEqual(new[] { "asset", last, middle }, DisplayColumnOrder(), "Other pins remain at the left.");
            window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Columns").menu.MenuItems().OfType<DropdownMenuAction>()
                .Single(action => action.name == "Unpin all columns").Execute();
            yield return WaitFor(() => !window.rootVisualElement.Query<Button>(className: "acmp-column-pin").ToList()
                .Any(pin => pin.ClassListContains("acmp-column-pinned")));
            yield return null; yield return null;
            CollectionAssert.AreEqual(original, DisplayColumnOrder(), "Unpin all restores the entire original order.");
        }

        [UnityTest]
        public IEnumerator Unpin_RestoresOriginalColumnOrder_AfterTabSwitchRebuildAndReopening()
        {
            yield return WaitFor(() => Table.columns.Count == 3 && HeaderButton("pin:" + Table.columns.Last().name) != null);
            var original = DisplayColumnOrder(); var last = original.Last();
            var width = Table.columns.First(column => column.name == last).width.value;
            var firstId = Tabs[0].name;
            Click(HeaderButton("pin:" + last));
            yield return WaitFor(() => HeaderButton("pin:" + last)?.ClassListContains("acmp-column-pinned") == true);
            Click(window.rootVisualElement.Q<Button>("addTableView"));
            yield return WaitFor(() => Tabs.Length == 2);
            Pick(window.rootVisualElement.Q<Button>(firstId));
            yield return WaitFor(() => HeaderButton("pin:" + last)?.ClassListContains("acmp-column-pinned") == true);
            window.CreateGUI();
            yield return WaitFor(() => HeaderButton("pin:" + last)?.ClassListContains("acmp-column-pinned") == true);
            window.Close(); window = null;
            window = EditorWindow.GetWindow<ComponentsTableWindow>("Components Table"); window.position = new Rect(80, 80, 1000, 500);
            yield return WaitFor(() => Tabs.Length == 2 && HeaderButton("pin:" + last)?.ClassListContains("acmp-column-pinned") == true);
            Click(HeaderButton("pin:" + last));
            yield return WaitFor(() => HeaderButton("pin:" + last)?.ClassListContains("acmp-column-pinned") == false);
            yield return null; yield return null;
            CollectionAssert.AreEqual(original, DisplayColumnOrder(), "Persisting a pin must not replace the original position.");
            Assert.AreEqual(width, Table.columns.First(column => column.name == last).width.value);
        }

        [UnityTest]
        public IEnumerator TabsRestoreIndependentTypesFiltersColumnsSortingAndScroll_AfterSwitchingAndReopening()
        {
            yield return WaitFor(() => Tabs.Length == 1 && Table.columns.Count > 2);
            var cost = typeof(Cost).FullName + ":_amount"; var title = typeof(TempTitleLocalization).FullName + ":_value";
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
            var rename = window.rootVisualElement.Q<TextField>("renameTableView");
            yield return WaitFor(() => rename.panel?.focusController.focusedElement is VisualElement focused && (focused == rename || rename.Contains(focused)));
            rename.value = "Balance";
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
            var cost = typeof(Cost).FullName + ":_amount"; var title = typeof(TempTitleLocalization).FullName + ":_value";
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

        [UnityTest]
        public IEnumerator GroupHeaders_ScrollWithTheirColumnsWithoutResizingBesidePinnedAssets()
        {
            Search.value = folder;
            var cost = typeof(Cost).FullName + ":_amount";
            yield return WaitFor(() => HeaderButton("pin:asset") != null);
            if (!HeaderButton("pin:asset").ClassListContains("acmp-column-pinned")) Click(HeaderButton("pin:asset"));
            yield return WaitFor(() => HeaderButton("pin:asset")?.ClassListContains("acmp-column-pinned") == true);
            foreach (var column in Table.columns.Where(column => column.name != "asset")) column.width = 500;
            var scroll = Table.Q<ScrollView>();
            yield return WaitFor(() => scroll.horizontalScroller.highValue > 20);
            scroll.horizontalScroller.value = 0;
            yield return null; yield return null;
            Func<Label> group = () => window.rootVisualElement.Q("componentGroups").Query<Label>().ToList()
                .FirstOrDefault(label => label.text == "Cost" && !label.ClassListContains("acmp-hidden"));
            Func<VisualElement> header = () => Table.Query<VisualElement>(className: "unity-multi-column-header__column").ToList()
                .First(element => element.name == cost);
            yield return WaitFor(() => group() != null && Mathf.Abs(group().worldBound.width - header().worldBound.width) < 0.5f
                && Mathf.Abs(header().worldBound.width - 500) < 0.5f);
            var before = group().worldBound;
            var cell = Table.Q("cell:" + weapons[0].EditorId() + ":" + cost);
            var cellBefore = cell.worldBound;
            scroll.horizontalScroller.value = 20;
            yield return WaitFor(() => Mathf.Abs(cell.worldBound.xMin - cellBefore.xMin + 20) < 0.5f
                && Mathf.Abs(group().worldBound.xMax - header().worldBound.xMax) < 0.5f);
            Assert.AreEqual(before.width, group().worldBound.width, 0.5f,
                "A group header must keep its column width when it moves behind pinned assets.");
            Assert.AreEqual(cell.worldBound.xMin - cellBefore.xMin, group().worldBound.xMin - before.xMin, 0.5f,
                "The group header and its cells must move by the same horizontal offset.");
        }

        [UnityTest]
        public IEnumerator PinnedColumns_KeepTheirPositionDuringHorizontalScrollTransitions()
        {
            Search.value = folder;
            var inspector = window.rootVisualElement.Q<Button>("showInspector");
            if (!inspector.ClassListContains("acmp-inspector-open")) Click(inspector);
            var cost = typeof(Cost).FullName + ":_amount";
            yield return WaitFor(() => HeaderButton("pin:" + cost) != null);
            if (!HeaderButton("pin:" + cost).ClassListContains("acmp-column-pinned")) Click(HeaderButton("pin:" + cost));
            yield return WaitFor(() => window.rootVisualElement.Q("pinned:" + cost)?.childCount > 0);
            foreach (var column in Table.columns.Where(column => column.name != "asset")) column.width = 500;
            var scroll = Table.Q<ScrollView>();
            yield return WaitFor(() => scroll.horizontalScroller.highValue > 10);
            var pinned = window.rootVisualElement.Q("pinned:" + cost);
            var names = window.rootVisualElement.Q("pinnedAssetNames");
            scroll.horizontalScroller.value = 0;
            var key = "cell:" + weapons[0].EditorId() + ":" + cost;
            yield return WaitFor(() => pinned.Q(key)?.worldBound.width == 500);
            var header = window.rootVisualElement.Query<VisualElement>(className: "acmp-pinned-column-header").ToList()
                .First(element => element.Q("header:" + cost) != null);
            var headerBounds = header.worldBound;
            var name = names.Query<Label>().ToList().First(label => label.text == weapons[0].name);
            var nameBounds = name.worldBound;
            foreach (var offset in new[] { 0f, 1f, 10f, 0f, 1f, 100f, 0f })
            {
                scroll.horizontalScroller.value = offset;
                Assert.IsFalse(pinned.ClassListContains("acmp-hidden"));
                Assert.AreEqual(names.style.left.value.value + names.style.width.value.value, pinned.style.left.value.value, 0.5f,
                    "The first pinned component must start after the asset column in the same scroll update.");
                var left = pinned.style.left.value.value;
                yield return null; yield return null;
                Assert.AreEqual(left, pinned.worldBound.xMin - pinned.parent.worldBound.xMin, 0.5f,
                    "Resolving the pinned header layout must not shift the column in a later frame.");
                Assert.AreEqual(Table.Q(key).worldBound.width, pinned.Q(key).worldBound.width, 0.5f,
                    "Clipping a wide pinned column must preserve its cell layout.");
                Assert.Less(pinned.worldBound.width, Table.Q(key).worldBound.width);
                Assert.AreEqual(headerBounds, header.worldBound, "Pinned headers must not change geometry at the start of scrolling.");
                Assert.AreEqual(nameBounds, name.worldBound, "Pinned asset names must not move when the underlying columns scroll.");
            }
        }

        [UnityTest]
        public IEnumerator ZoomAndAlignment_AreGlobalAcrossTabs_WithoutCompoundingColumnWidths_AndSurviveReopening()
        {
            yield return WaitFor(() => Table.columns.Count > 2 && Tabs[0].worldBound.height > 0);
            Search.value = folder;
            var cost = typeof(Cost).FullName + ":_amount";
            var key = "cell:" + weapons[0].EditorId() + ":" + cost;
            var status = window.rootVisualElement.Q("tableStatusBar");
            Assert.Greater(status.IndexOf(status.Q("tableZoom")), status.IndexOf(status.Q("tableConsoleToggle")));
            Table.columns.First(column => column.name == cost).width = 320;
            var firstId = Tabs[0].name; var rows = Table.itemsSource;
            window.rootVisualElement.Q<SliderInt>("tableZoomSlider").value = 120;
            yield return WaitFor(() => Mathf.Approximately(Table.fixedItemHeight, 33.6f));
            Assert.AreSame(rows, Table.itemsSource); Assert.AreEqual(384, Table.columns.First(column => column.name == cost).width.value, 0.01f);
            Assert.AreEqual(120, window.rootVisualElement.Q<SliderInt>("tableZoomSlider").value);
            ExecuteViewMenu("Cell alignment/Center");
            Click(window.rootVisualElement.Q<Button>("addTableView")); yield return WaitFor(() => Tabs.Length == 2);
            Assert.AreEqual(120, window.rootVisualElement.Q<SliderInt>("tableZoomSlider").value);
            window.rootVisualElement.Q<SliderInt>("tableZoomSlider").value = 115; ExecuteViewMenu("Cell alignment/Right");
            Pick(window.rootVisualElement.Q<Button>(firstId));
            yield return WaitFor(() => Mathf.Approximately(Table.fixedItemHeight, 32.2f) && Search.value == folder);
            Assert.AreEqual(368, Table.columns.First(column => column.name == cost).width.value, 0.01f);
            yield return WaitFor(() => Table.Q(key)?.Q<TextElement>()?.resolvedStyle.unityTextAlign == TextAnchor.MiddleRight);
            ExecuteViewMenu("Zoom/100%");
            Assert.AreEqual(320, Table.columns.First(column => column.name == cost).width.value, 0.01f);
            window.rootVisualElement.Q<SliderInt>("tableZoomSlider").value = 115;
            window.Close(); window = EditorWindow.GetWindow<ComponentsTableWindow>("Components Table"); window.position = new Rect(80, 80, 1000, 500);
            yield return WaitFor(() => Mathf.Approximately(Table.fixedItemHeight, 32.2f) && Tabs.Length == 2);
            Assert.AreEqual(115, window.rootVisualElement.Q<SliderInt>("tableZoomSlider").value);
            Assert.AreEqual(368, Table.columns.First(column => column.name == cost).width.value, 0.01f);
            yield return WaitFor(() => Table.Q(key)?.Q<TextElement>()?.resolvedStyle.unityTextAlign == TextAnchor.MiddleRight);
        }

        [UnityTest]
        public IEnumerator ZoomAndAlignment_ApplyToPreviewsNativeEditorsAndPinnedAssets_WhileKeepingRowsVirtualized()
        {
            var previousSimple = EditorPrefs.GetBool(ComponentsTableWindow.SimpleViewPreferenceKey, true);
            try
            {
                yield return WaitFor(() => Table.columns.Count > 2);
                var probe = weapons[0].ComponentsContainer.Add<SharedPreviewComponent>();
                probe.enabled = true; probe.mode = FilterProbeMode.Burst; probe.asset = basic; probe.color = Color.blue;
                window.Refresh(true);
                Search.value = folder;
                window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = true;
                var key = "cell:" + weapons[0].EditorId() + ":" + typeof(Cost).FullName + ":_amount";
                ExecuteViewMenu("Zoom/120%"); ExecuteViewMenu("Cell alignment/Center");
                yield return WaitFor(() => Table.Q(key)?.Q<Label>("cellPreview") is Label preview && Mathf.Approximately(preview.resolvedStyle.fontSize, 14.4f) && Mathf.Abs(Table.Q(key).worldBound.height - 33.6f) <= 0.5f);
                Assert.AreEqual(TextAnchor.MiddleCenter, Table.Q(key).Q<Label>("cellPreview").resolvedStyle.unityTextAlign);
                Assert.AreEqual(33.6f, Table.Q(key).worldBound.height, 0.5f);
                yield return WaitFor(() => Mathf.Abs(Table.Q(className: "unity-multi-column-header").worldBound.height - 31.2f) <= 0.5f);
                Assert.AreEqual(14.4f, Table.Q<Label>(className: "acmp-table-asset-name").resolvedStyle.fontSize, 0.01f);
                Assert.AreEqual(TextAnchor.MiddleLeft, Table.Q<Label>(className: "acmp-table-asset-name").resolvedStyle.unityTextAlign);
                var titleKey = "cell:" + weapons[0].EditorId() + ":" + typeof(TempTitleLocalization).FullName + ":_value";
                Assert.AreEqual(TextAnchor.MiddleCenter, Table.Q(titleKey).Q<Label>("cellPreview").resolvedStyle.unityTextAlign);
                Func<string, VisualElement> probeCell = path => Table.Q("cell:" + weapons[0].EditorId() + ":" + typeof(SharedPreviewComponent).FullName + ":" + path);
                foreach (var path in new[] { "enabled", "mode", "asset" })
                    Assert.AreEqual(TextAnchor.MiddleLeft, probeCell(path).Q<Label>("cellPreview").resolvedStyle.unityTextAlign);
                Assert.Less(Table.Query(className: "unity-collection-view__item").ToList().Count, weapons.Length);
                yield return WaitFor(() => HeaderButton("pin:asset") != null);
                if (!HeaderButton("pin:asset").ClassListContains("acmp-column-pinned")) Click(HeaderButton("pin:asset"));
                yield return WaitFor(() => HeaderButton("pin:asset")?.ClassListContains("acmp-column-pinned") == true);
                var scroll = Table.Q<ScrollView>();
                yield return WaitFor(() => scroll.horizontalScroller.highValue > 100);
                var settledAt = EditorApplication.timeSinceStartup + 0.1;
                yield return WaitFor(() => EditorApplication.timeSinceStartup >= settledAt);
                scroll.horizontalScroller.value = 100;
                yield return WaitFor(() => !window.rootVisualElement.Q("pinnedAssetNames").ClassListContains("acmp-hidden"));
                Assert.AreEqual(TextAnchor.MiddleLeft, window.rootVisualElement.Q<Label>(className: "acmp-pinned-name").resolvedStyle.unityTextAlign);
                window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = false;
                yield return WaitFor(() => Table.Q(key)?.Q<IntegerField>()?.Q("unity-text-input")?.Q<TextElement>() is TextElement text && Mathf.Approximately(text.resolvedStyle.fontSize, 14.4f));
                var input = Table.Q(key).Q<IntegerField>().Q("unity-text-input").Q<TextElement>();
                Assert.AreEqual(14.4f, input.resolvedStyle.fontSize, 0.01f);
                Assert.AreEqual(TextAnchor.MiddleCenter, input.resolvedStyle.unityTextAlign);
                ExecuteViewMenu("Cell alignment/Right"); yield return null;
                Assert.AreEqual(TextAnchor.MiddleRight, input.resolvedStyle.unityTextAlign);
                yield return WaitFor(() => probeCell("asset")?.Q<ObjectField>()?.Query<Label>().ToList().Any(label => label.worldBound.width > 0 && label.worldBound.height > 0) == true);
                Assert.AreEqual(TextAnchor.MiddleLeft, probeCell("asset").Q<ObjectField>().Query<Label>().ToList().First(label => label.worldBound.width > 0 && label.worldBound.height > 0).resolvedStyle.unityTextAlign);
                Assert.AreNotEqual(Justify.FlexEnd, probeCell("enabled").Q<Toggle>().Q(className: "unity-toggle__input").resolvedStyle.justifyContent);
                ExecuteViewMenu("Cell alignment/Left"); yield return null;
                Assert.AreEqual(TextAnchor.MiddleLeft, input.resolvedStyle.unityTextAlign);
                using (var wheel = WheelEvent.GetPooled(new Event { type = EventType.ScrollWheel, delta = new Vector2(0, 1), modifiers = EventModifiers.Control, mousePosition = scroll.contentViewport.worldBound.center }))
                {
                    wheel.target = scroll.contentViewport;
                    scroll.contentViewport.SendEvent(wheel);
                }
                Assert.AreEqual(110, window.rootVisualElement.Q<SliderInt>("tableZoomSlider").value);
                var reset = window.rootVisualElement.Q<Button>("tableZoomReset");
                yield return WaitFor(() => reset.worldBound.width > 0 && reset.worldBound.height > 0);
                Click(reset);
                Assert.AreEqual(100, window.rootVisualElement.Q<SliderInt>("tableZoomSlider").value);
                var slider = window.rootVisualElement.Q<SliderInt>("tableZoomSlider");
                Assert.AreEqual(100, slider.value);
                slider.value = 103;
                Assert.AreEqual(105, window.rootVisualElement.Q<SliderInt>("tableZoomSlider").value);
                Assert.AreEqual(105, slider.value);
                slider.value = 117;
                Assert.AreEqual(115, window.rootVisualElement.Q<SliderInt>("tableZoomSlider").value);
                Assert.AreEqual(115, slider.value);
                var statusBar = window.rootVisualElement.Q("tableStatusBar"); var zoom = window.rootVisualElement.Q("tableZoom");
                zoom.style.display = DisplayStyle.None;
                yield return null; yield return null;
                var compactHeight = statusBar.worldBound.height;
                zoom.style.display = DisplayStyle.Flex;
                yield return WaitFor(() => zoom.worldBound.height > 0);
                yield return null;
                Assert.AreEqual(compactHeight, statusBar.worldBound.height, 0.5f, "Zoom controls must fit the original status bar height.");
                window.rootVisualElement.Q<SliderInt>("tableZoomSlider").value = 1;
                Assert.AreEqual(80, window.rootVisualElement.Q<SliderInt>("tableZoomSlider").value);
                window.rootVisualElement.Q<SliderInt>("tableZoomSlider").value = 999;
                Assert.AreEqual(120, window.rootVisualElement.Q<SliderInt>("tableZoomSlider").value);
                Assert.AreEqual(0, weapons[0].ComponentsContainer.TryGet(out Cost value) ? value.Amount : -1);
            }
            finally { EditorPrefs.SetBool(ComponentsTableWindow.SimpleViewPreferenceKey, previousSimple); }
        }

        [UnityTest]
        public IEnumerator TexturePreviews_RespectSizeAlignmentAndRecycling_AndUseNativePickersWithUndo()
        {
            var previousSimple = EditorPrefs.GetBool(ComponentsTableWindow.SimpleViewPreferenceKey, true);
            try
            {
                var texture = new Texture2D(16, 8) { name = "Wide texture" };
                texture.SetPixels(Enumerable.Repeat(Color.blue, 128).ToArray()); texture.Apply();
                AssetDatabase.CreateAsset(texture, folder + "/Texture.asset");
                var alternateTexture = new Texture2D(8, 8) { name = "Alternate texture" }; alternateTexture.Apply();
                AssetDatabase.CreateAsset(alternateTexture, folder + "/AlternateTexture.asset");
                var sprite = Sprite.Create(texture, new Rect(8, 0, 8, 8), Vector2.one * 0.5f, 100, 0, SpriteMeshType.FullRect);
                sprite.name = "Cropped sprite"; AssetDatabase.AddObjectToAsset(sprite, texture);
                for (var index = 0; index < weapons.Length; index++)
                {
                    var images = weapons[index].ComponentsContainer.Add<TableImageProbe>();
                    images.sprite = index % 2 == 0 ? sprite : null; images.texture = texture;
                }
                window.Refresh(true); Search.value = folder;
                window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = true;
                var spriteColumn = typeof(TableImageProbe).FullName + ":sprite"; var textureColumn = typeof(TableImageProbe).FullName + ":texture";
                foreach (var column in Table.columns) column.visible = column.name == "asset" || column.name == spriteColumn || column.name == textureColumn;
                Func<int, string, VisualElement> cell = (index, column) => Table.Q("cell:" + weapons[index].EditorId() + ":" + column);
                Func<int, string, Image> image = (index, column) => cell(index, column)?.Q<Image>("cellPreview");
                window.rootVisualElement.Q<SliderInt>("tableTextureSizeSlider").value = 4;
                yield return WaitFor(() => image(0, spriteColumn)?.sprite == sprite && image(0, spriteColumn).worldBound.height == 60 && Table.fixedItemHeight == 65);
                Assert.AreSame(texture, image(0, textureColumn).image);
                Assert.IsNull(image(1, spriteColumn).sprite);
                Assert.IsEmpty(Table.Query<PropertyField>().ToList());
                ExecuteViewMenu("Texture size/0 px");
                yield return WaitFor(() => Table.fixedItemHeight == 28);
                foreach (var size in new[] { 20, 30, 40, 80, 100, 120, 160, 200 })
                {
                    ExecuteViewMenu("Texture size/" + size + " px");
                    yield return WaitFor(() => image(0, spriteColumn)?.worldBound.height == size && Table.fixedItemHeight == Mathf.Max(28, size + 5));
                }
                ExecuteViewMenu("Texture size/80 px");
                foreach (var alignment in new[] { "Left", "Center", "Right" })
                {
                    ExecuteViewMenu("Cell alignment/" + alignment); yield return null; yield return null;
                    var bounds = cell(0, spriteColumn).worldBound; var preview = image(0, spriteColumn).worldBound;
                    Assert.AreEqual(alignment == "Left" ? bounds.xMin + 6 : alignment == "Right" ? bounds.xMax - 7 : bounds.center.x - 0.5f,
                        alignment == "Left" ? preview.xMin : alignment == "Right" ? preview.xMax : preview.center.x, 1);
                }
                foreach (var column in new[] { spriteColumn, textureColumn })
                {
                    var target = cell(0, column);
                    using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = target.worldBound.center })) target.SendEvent(down);
                    using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = target.worldBound.center })) target.SendEvent(up);
                    using (var edit = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = KeyCode.F2 })) Table.SendEvent(edit);
                    yield return WaitFor(() => cell(0, column)?.Q<ObjectField>("textureObjectField")?.worldBound.width > 0);
                    Assert.AreEqual(cell(0, column).contentRect.width, cell(0, column).Q<ObjectField>("textureObjectField").worldBound.width, 1,
                        "The picker must fill the cell while its preview follows the alignment.");
                    var editor = cell(0, column).Q<ObjectField>("textureObjectField");
                    editor.Q<VisualElement>(className: "unity-object-field__object").Focus();
                    yield return null;
                    using (var finish = KeyUpEvent.GetPooled(new Event { type = EventType.KeyUp, keyCode = KeyCode.Escape }))
                        editor.SendEvent(finish);
                    yield return WaitFor(() => cell(0, column)?.Q("texturePicker") == null && !image(0, column).ClassListContains("acmp-hidden"));
                    yield return null;
                    Assert.AreEqual(80, image(0, column).worldBound.width);
                    Assert.AreEqual(80, image(0, column).worldBound.height, "Finishing a Simple view edit must restore the chosen preview size.");
                }
                var scroll = Table.Q<ScrollView>(); scroll.verticalScroller.value = 40 * Table.fixedItemHeight;
                yield return WaitFor(() => image(40, spriteColumn)?.sprite == sprite);
                Assert.IsNull(image(41, spriteColumn).sprite, "An empty recycled Sprite cell must clear the previous image.");
                Assert.AreSame(texture, image(40, textureColumn).image);
                Assert.Less(Table.Query(className: "unity-collection-view__item").ToList().Count, weapons.Length);
                scroll.verticalScroller.value = 0;
                window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = false;
                yield return WaitFor(() => cell(0, spriteColumn)?.Q<Image>("texturePreview")?.worldBound.height == 80 && Table.fixedItemHeight == 105);
                var picker = cell(0, textureColumn).Q<ObjectField>("textureObjectField");
                Assert.AreEqual(cell(0, textureColumn).contentRect.width, picker.worldBound.width, 1);
                foreach (var alignment in new[] { "Left", "Center", "Right" })
                {
                    ExecuteViewMenu("Cell alignment/" + alignment); yield return null; yield return null;
                    var bounds = cell(0, textureColumn).worldBound; var preview = cell(0, textureColumn).Q<Image>("texturePreview").worldBound;
                    Assert.AreEqual(alignment == "Left" ? bounds.xMin + 6 : alignment == "Right" ? bounds.xMax - 7 : bounds.center.x - 0.5f,
                        alignment == "Left" ? preview.xMin : alignment == "Right" ? preview.xMax : preview.center.x, 1);
                    Assert.AreEqual(cell(0, textureColumn).contentRect.width, picker.worldBound.width, 1);
                }
                Assert.AreEqual(typeof(Texture), picker.objectType); Assert.IsFalse(picker.allowSceneObjects);
                var previousTexture = weapons[0].ComponentsContainer.TryGet(out TableImageProbe original) ? original.texture : null;
                picker.value = alternateTexture;
                yield return WaitFor(() => weapons[0].ComponentsContainer.TryGet(out TableImageProbe changed) && changed.texture != previousTexture);
                Undo.PerformUndo();
                yield return WaitFor(() => weapons[0].ComponentsContainer.TryGet(out TableImageProbe restored) && restored.texture == previousTexture);
                ExecuteViewMenu("Texture size/0 px");
                yield return WaitFor(() => Table.fixedItemHeight == 28 && cell(0, textureColumn)?.Q<ObjectField>("textureObjectField")?.worldBound.width > 0);
                foreach (var column in new[] { spriteColumn, textureColumn })
                {
                    Assert.IsNull(cell(0, column).Q<Image>("texturePreview"));
                    Assert.AreEqual(cell(0, column).contentRect.width, cell(0, column).Q<ObjectField>("textureObjectField").worldBound.width, 1);
                }
                window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = true;
                yield return WaitFor(() => cell(0, spriteColumn)?.Q<Label>("cellPreview")?.text == sprite.name
                    && cell(0, textureColumn)?.Q<Label>("cellPreview")?.text == texture.name);
                Assert.IsNull(image(0, spriteColumn)); Assert.IsNull(image(0, textureColumn));
                Assert.AreEqual("None", cell(1, spriteColumn).Q<Label>("cellPreview").text);
                ExecuteViewMenu("Texture size/80 px");
                yield return WaitFor(() => image(0, spriteColumn)?.sprite == sprite && Table.fixedItemHeight == 85);
                Table.columns.First(column => column.name == spriteColumn).visible = false;
                Table.columns.First(column => column.name == textureColumn).visible = false;
                yield return WaitFor(() => Table.fixedItemHeight == 28);
                ExecuteViewMenu("Texture size/0 px");
                window.Close(); window = EditorWindow.GetWindow<ComponentsTableWindow>(); window.position = new Rect(80, 80, 1000, 500);
                Assert.AreEqual(0, EditorPrefs.GetInt(ComponentsTableWindow.TextureSizePreferenceKey));
                Table.columns.First(column => column.name == spriteColumn).visible = true;
                yield return WaitFor(() => cell(0, spriteColumn)?.Q<Label>("cellPreview")?.text == sprite.name);
                Assert.AreEqual(28, Table.fixedItemHeight);
            }
            finally { EditorPrefs.SetBool(ComponentsTableWindow.SimpleViewPreferenceKey, previousSimple); }
        }

        [UnityTest]
        public IEnumerator PresentationSliders_MatchStyles_AndPersistIndependentVisibility()
        {
            var control = window.rootVisualElement.Q("tableTextureSize");
            var slider = control.Q<SliderInt>("tableTextureSizeSlider");
            var status = window.rootVisualElement.Q("tableStatusBar");
            yield return WaitFor(() => control.worldBound.width > 0 && status.worldBound.height > 0);
            Assert.Greater(status.IndexOf(status.Q("tableZoom")), status.IndexOf(control));
            Assert.Greater(status.IndexOf(control), status.IndexOf(status.Q("tableConsoleToggle")));
            Assert.AreSame(status.Q("tableZoom"), status.Children().Last(), "Table zoom stays at the right edge.");
            Assert.AreEqual(DisplayStyle.Flex, control.resolvedStyle.display);
            var height = status.worldBound.height;
            var zoomControl = window.rootVisualElement.Q("tableZoom");
            Assert.AreEqual(DisplayStyle.Flex, zoomControl.resolvedStyle.display);
            Assert.AreEqual(zoomControl.worldBound.height, control.worldBound.height, 0.5f);
            Assert.AreEqual(zoomControl.Q<Button>("tableZoomReset").worldBound.width, control.Q<Button>("tableTextureSizeReset").worldBound.width, 0.5f);
            Assert.AreEqual(zoomControl.Q<SliderInt>().worldBound.width, slider.worldBound.width, 0.5f);
            var menu = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:View").menu;
            var action = menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Texture size slider");
            action.UpdateActionStatus(null); Assert.IsTrue((action.status & DropdownMenuAction.Status.Checked) != 0);
            var zoomAction = menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Zoom slider");
            zoomAction.UpdateActionStatus(null); Assert.IsTrue((zoomAction.status & DropdownMenuAction.Status.Checked) != 0);
            zoomAction.Execute();
            yield return WaitFor(() => zoomControl.resolvedStyle.display == DisplayStyle.None);
            Assert.AreEqual(DisplayStyle.Flex, control.resolvedStyle.display, "Visibility controls are independent.");
            ExecuteViewMenu("Zoom/110%");
            Assert.AreEqual(110, zoomControl.Q<SliderInt>().value);
            slider.value = 0;
            Assert.AreEqual(0, EditorPrefs.GetInt(ComponentsTableWindow.TextureSizePreferenceKey));
            Assert.AreEqual("0 px", control.Q<Button>("tableTextureSizeReset").text);
            ExecuteViewMenu("Texture size/60 px");
            Assert.AreEqual(4, slider.value);
            Assert.AreEqual("0 px", control.Q<Button>("tableTextureSizeReset").text);
            StringAssert.Contains("60 px", slider.tooltip);
            slider.value = slider.highValue;
            Assert.AreEqual(200, EditorPrefs.GetInt(ComponentsTableWindow.TextureSizePreferenceKey));
            Click(control.Q<Button>("tableTextureSizeOut"));
            Assert.AreEqual(160, EditorPrefs.GetInt(ComponentsTableWindow.TextureSizePreferenceKey));
            Click(control.Q<Button>("tableTextureSizeIn"));
            StringAssert.Contains("200 px", control.Q<SliderInt>("tableTextureSizeSlider").tooltip);
            Click(control.Q<Button>("tableTextureSizeReset"));
            Assert.AreEqual(0, slider.value);
            Assert.AreEqual(0, EditorPrefs.GetInt(ComponentsTableWindow.TextureSizePreferenceKey));
            slider.value = slider.highValue;
            action.Execute();
            yield return WaitFor(() => control.resolvedStyle.display == DisplayStyle.None);
            action.UpdateActionStatus(null); Assert.AreEqual(DropdownMenuAction.Status.Normal, action.status);
            Assert.AreEqual(height, status.worldBound.height, 0.5f, "Hiding the slider must not change the status bar height.");
            window.Close();
            ComponentsTableWindow.OpenFor(new Object[] { weapons[0] }, "_componentsContainer");
            window = EditorWindow.GetWindow<ComponentsTableWindow>();
            yield return null;
            control = window.rootVisualElement.Q("tableTextureSize");
            Assert.AreEqual(DisplayStyle.None, control.resolvedStyle.display);
            StringAssert.Contains("200 px", control.Q<SliderInt>("tableTextureSizeSlider").tooltip);
            zoomControl = window.rootVisualElement.Q("tableZoom");
            Assert.AreEqual(DisplayStyle.None, zoomControl.resolvedStyle.display);
            ExecuteViewMenu("Zoom slider");
            yield return WaitFor(() => zoomControl.resolvedStyle.display == DisplayStyle.Flex);
            Assert.IsTrue(EditorPrefs.GetBool(ComponentsTableWindow.TableZoomSliderPreferenceKey));
            ExecuteViewMenu("Texture size slider");
            yield return WaitFor(() => control.resolvedStyle.display == DisplayStyle.Flex);
            Assert.IsTrue(EditorPrefs.GetBool(ComponentsTableWindow.TextureSizeSliderPreferenceKey));
        }

        private void ExecuteViewMenu(string name) => window.rootVisualElement.Q<ToolbarMenu>("tableMenu:View").menu.MenuItems()
            .OfType<DropdownMenuAction>().Single(action => action.name == name).Execute();

        private static void Menu(Button tab, string name)
        {
            var menu = new DropdownMenu();
            using (var trigger = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 1, mousePosition = tab.worldBound.center }))
            using (var populate = ContextualMenuPopulateEvent.GetPooled(trigger, menu, tab, null)) tab.SendEvent(populate);
            menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == name).Execute();
        }
        private string[] DisplayColumnOrder() => Table.Query<VisualElement>(className: "unity-multi-column-header__column").ToList()
            .OrderBy(header => header.worldBound.xMin).Select(header => header.name).ToArray();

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
