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
    public sealed class ComponentsTableRecyclingTests
    {
        [UnityTest]
        public IEnumerator SimpleView_DefaultsToEnabledAndRemembersTheLastChoice()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            var key = ComponentsTableWindow.SimpleViewPreferenceKey;
            var hadPreference = EditorPrefs.HasKey(key);
            var previousPreference = EditorPrefs.GetBool(key);
            ComponentsTableWindow window = null;
            try
            {
                EditorPrefs.DeleteKey(key);
                window = ScriptableObject.CreateInstance<ComponentsTableWindow>();
                window.CreateGUI();
                window.ShowUtility();
                yield return null;
                var toggle = window.rootVisualElement.Q<ToolbarToggle>("simpleView");
                Assert.IsTrue(toggle.value);
                Assert.IsTrue(toggle.ClassListContains("acmp-simple-view-active"));
                Assert.Greater(toggle.resolvedStyle.backgroundColor.r, toggle.resolvedStyle.backgroundColor.b, "Active mode should have a warm yellow background.");
                toggle.value = false;
                Assert.IsFalse(toggle.ClassListContains("acmp-simple-view-active"));
                window.Close();
                window = ScriptableObject.CreateInstance<ComponentsTableWindow>();
                window.CreateGUI();
                window.ShowUtility();
                yield return null;
                toggle = window.rootVisualElement.Q<ToolbarToggle>("simpleView");
                Assert.IsFalse(toggle.value);
                toggle.value = true;
                Assert.IsTrue(toggle.ClassListContains("acmp-simple-view-active"));
                window.Close();
                window = ScriptableObject.CreateInstance<ComponentsTableWindow>();
                window.CreateGUI();
                window.ShowUtility();
                yield return null;
                Assert.IsTrue(window.rootVisualElement.Q<ToolbarToggle>("simpleView").value);
            }
            finally
            {
                if (window != null) window.Close();
                if (hadPreference) EditorPrefs.SetBool(key, previousPreference);
                else EditorPrefs.DeleteKey(key);
            }
        }

        [UnityTest]
        public IEnumerator TwoHundredRows_ReuseFields_KeepSelectionAndEditTheRecycledOwner() => ExerciseRows(false);

        [UnityTest]
        public IEnumerator SimpleView_TwoHundredRows_EditOnDemandAndPreserveSelectionAcrossModeChanges() => ExerciseRows(true);

        private IEnumerator ExerciseRows(bool simple)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            var hadPreference = EditorPrefs.HasKey(ComponentsTableWindow.SimpleViewPreferenceKey);
            var previousPreference = EditorPrefs.GetBool(ComponentsTableWindow.SimpleViewPreferenceKey);
            var hadViews = EditorPrefs.HasKey(ComponentsTableWindow.ViewsPreferenceKey);
            var previousViews = EditorPrefs.GetString(ComponentsTableWindow.ViewsPreferenceKey);
            // OpenFor reuses an open window, including its in-memory tab state.
            foreach (var open in Resources.FindObjectsOfTypeAll<ComponentsTableWindow>()) open.Close();
            yield return null;
            EditorPrefs.DeleteKey(ComponentsTableWindow.ViewsPreferenceKey);
            var folder = "Assets/RecyclingTest_" + Guid.NewGuid().ToString("N");
            var buffersBefore = Resources.FindObjectsOfTypeAll<ComponentEditBuffer>().Length;
            ComponentsTableWindow window = null;
            AssetDatabase.CreateFolder("Assets", folder.Substring(7));
            var assets = new WeaponAsset[200];
            try
            {
                AssetDatabase.StartAssetEditing();
                try
                {
                    for (var i = 0; i < assets.Length; i++)
                    {
                        var asset = assets[i] = ScriptableObject.CreateInstance<WeaponAsset>();
                        asset.ComponentsContainer.Add<Cost>().Amount = i;
                        asset.ComponentsContainer.Add<Power>().Min = i;
                        if (simple) asset.ComponentsContainer.Add<ColorComponent>().Color = new Color(i / 199f, 0.25f, 1 - i / 199f, i == 100 ? 0.5f : 1);
                        if (i == 0) asset.ComponentsContainer.Add<TempTitleLocalization>().Value = "first";
                        AssetDatabase.CreateAsset(asset, folder + "/Row" + i.ToString("D3") + ".asset");
                    }
                }
                finally { AssetDatabase.StopAssetEditing(); }
                var source = ScriptableObject.CreateInstance<ComponentsAsset>();
                source.Container.Add<Cost>().Amount = 800;
                AssetDatabase.CreateAsset(source, folder + "/Shared.asset");
                ComponentEditorOperations.FromAsset(new Object[] { assets[100] }, "_componentsContainer", typeof(Cost), source, true, true);
                ComponentsTableWindow.OpenFor(new Object[] { assets[0] }, "_componentsContainer");
                window = EditorWindow.GetWindow<ComponentsTableWindow>();
                window.position = new Rect(60, 60, 1100, 650);
                window.rootVisualElement.Q<ToolbarSearchField>("assetFilter").value = folder;
                window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = simple;
                var table = window.rootVisualElement.Q<MultiColumnListView>();
                foreach (var column in table.columns)
                    column.visible = column.name == "asset" || column.name.StartsWith(typeof(Cost).FullName + ":")
                        || column.name.StartsWith(typeof(Power).FullName + ":") || column.name.StartsWith(typeof(TempTitleLocalization).FullName + ":")
                        || (simple && column.name.StartsWith(typeof(ColorComponent).FullName + ":"));
                Func<int, Type, string, VisualElement> cell = (row, type, path) => table.Q("cell:" + assets[row].EditorId() + ":" + type.FullName + ":" + path);
                yield return WaitFor(() => cell(0, typeof(Cost), "_amount")?.worldBound.width > 0
                    && (simple ? cell(0, typeof(Cost), "_amount")?.Q<Label>("cellPreview")?.text == "0"
                        : cell(0, typeof(Cost), "_amount")?.Q<IntegerField>()?.worldBound.width > 0));
                // Let delayed view restoration and project refresh finish before
                // driving scrolling; these are independent of cell recycling.
                var readyAt = EditorApplication.timeSinceStartup + 0.2;
                while (EditorApplication.timeSinceStartup < readyAt) yield return null;
                if (simple)
                {
                    Assert.IsEmpty(table.Query<PropertyField>().ToList());
                    Assert.AreEqual(buffersBefore, Resources.FindObjectsOfTypeAll<ComponentEditBuffer>().Length,
                        "Browsing in Simple view must not allocate editing buffers.");
                }
                var firstCell = cell(0, typeof(Cost), "_amount");
                using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = firstCell.worldBound.center })) firstCell.SendEvent(down);
                using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = firstCell.worldBound.center })) firstCell.SendEvent(up);
                Assert.AreSame(assets[0], window.GetContext().SelectedCells.Single().Owner);
                var browsingBuffers = Resources.FindObjectsOfTypeAll<ComponentEditBuffer>().Length;
                var fields = table.Query<PropertyField>().ToList();
                var previews = table.Query<Label>("cellPreview").ToList();
                var swatches = table.Query<ComponentsTableWindow.SimpleColorPreview>().ToList();
                if (simple) Assert.AreEqual(new Color(0, 0.25f, 1, 1), cell(0, typeof(ColorComponent), "_color").Q<ComponentsTableWindow.SimpleColorPreview>().Value);
                var scroll = table.Q<ScrollView>();
                scroll.verticalScroller.value = 100 * table.fixedItemHeight;
                yield return WaitFor(() => simple ? cell(100, typeof(Cost), "_amount")?.Q<Label>("cellPreview")?.text == "800"
                    : cell(100, typeof(Cost), "_amount")?.Q<IntegerField>()?.value == 800);
                if (simple)
                {
                    Assert.IsNull(cell(100, typeof(Cost), "_amount").Q<PropertyField>());
                    Assert.AreEqual(new Color(100 / 199f, 0.25f, 1 - 100 / 199f, 0.5f), cell(100, typeof(ColorComponent), "_color").Q<ComponentsTableWindow.SimpleColorPreview>().Value);
                    Assert.IsNotNull(cell(100, typeof(Cost), "_amount").Q<Button>("sharedSourcePicker"));
                }
                else Assert.IsFalse(cell(100, typeof(Cost), "_amount").Q<IntegerField>().enabledInHierarchy);
                scroll.verticalScroller.value = scroll.verticalScroller.highValue;
                yield return WaitFor(() => simple ? cell(199, typeof(Cost), "_amount")?.Q<Label>("cellPreview")?.text == "199"
                    : cell(199, typeof(Cost), "_amount")?.Q<IntegerField>()?.value == 199);
                Assert.Greater(simple ? previews.Intersect(table.Query<Label>("cellPreview").ToList()).Count()
                    : fields.Intersect(table.Query<PropertyField>().ToList()).Count(), 0,
                    "Scrolling must reuse existing native fields instead of rebuilding every cell.");
                if (simple)
                {
                    Assert.AreEqual(new Color(1, 0.25f, 0, 1), cell(199, typeof(ColorComponent), "_color").Q<ComponentsTableWindow.SimpleColorPreview>().Value);
                    Assert.Greater(swatches.Intersect(table.Query<ComponentsTableWindow.SimpleColorPreview>().ToList()).Count(), 0,
                        "Color swatches must be reused when their owner changes.");
                    Assert.IsEmpty(table.Query<ColorField>().ToList());
                    Assert.AreEqual(browsingBuffers, Resources.FindObjectsOfTypeAll<ComponentEditBuffer>().Length,
                        "Scrolling color previews must not allocate buffers beyond the existing selection editor.");
                }
                Assert.AreSame(assets[0], window.GetContext().SelectedCells.Single().Owner,
                    "Recycling a visual must not move a selected address to another asset.");
                if (simple)
                {
                    var target = cell(199, typeof(Cost), "_amount");
                    using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = target.worldBound.center })) target.SendEvent(down);
                    using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = target.worldBound.center })) target.SendEvent(up);
                    using (var key = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = KeyCode.F2 })) table.SendEvent(key);
                    yield return WaitFor(() => cell(199, typeof(Cost), "_amount").Q<IntegerField>()?.worldBound.width > 0);
                    Assert.AreEqual(1, table.Query<PropertyField>().ToList().Count,
                        "Only the cell being edited should create a native editor.");
                }
                var input = cell(199, typeof(Cost), "_amount").Q<IntegerField>();
                Assert.IsTrue(input.enabledInHierarchy);
                input.value = 777;
                yield return WaitFor(() => Amount(assets[199]) == 777);
                Assert.AreEqual(0, Amount(assets[0]));
                Assert.AreEqual(800, Amount(assets[100]));
                if (simple)
                {
                    using (var key = KeyUpEvent.GetPooled(new Event { type = EventType.KeyUp, keyCode = KeyCode.Return })) input.SendEvent(key);
                    yield return WaitFor(() => cell(199, typeof(Cost), "_amount").Q<PropertyField>() == null);
                    Assert.AreEqual("777", cell(199, typeof(Cost), "_amount").Q<Label>("cellPreview").text);
                }
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                yield return WaitFor(() => Amount(assets[199]) == 199 && (simple
                    ? cell(199, typeof(Cost), "_amount").Q<Label>("cellPreview").text == "199" : input.value == 199));
                Undo.PerformRedo();
                yield return WaitFor(() => Amount(assets[199]) == 777);
                var add = cell(199, typeof(TempTitleLocalization), "_value").Q<Button>();
                Assert.IsNotNull(add);
                scroll.horizontalScroller.value = scroll.horizontalScroller.highValue;
                yield return WaitFor(() => add.panel.Pick(add.worldBound.center) == add);
                using (var down = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = add.worldBound.center })) add.SendEvent(down);
                using (var up = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = add.worldBound.center })) add.SendEvent(up);
                yield return WaitFor(() => assets[199].ComponentsContainer.TryGet(out TempTitleLocalization _));
                Assert.IsFalse(assets[198].ComponentsContainer.TryGet(out TempTitleLocalization _));
                for (var i = 0; i < 12; i++)
                {
                    scroll.verticalScroller.value = scroll.verticalScroller.highValue * (i % 2);
                    yield return null;
                }
                Assert.Less(Resources.FindObjectsOfTypeAll<ComponentEditBuffer>().Length - buffersBefore, 150,
                    "Buffers must remain bounded by the viewport, not the 200 asset rows.");
                Assert.AreEqual(0, Amount(assets[0])); Assert.AreEqual(777, Amount(assets[199]));
                if (simple)
                {
                    Assert.IsEmpty(table.Query<PropertyField>().ToList());
                    var selection = window.GetContext().SelectedCells.Select(selected => selected.Owner).ToArray();
                    window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = false;
                    yield return WaitFor(() => table.Query<PropertyField>().ToList().Count > 0);
                    CollectionAssert.AreEqual(selection, window.GetContext().SelectedCells.Select(selected => selected.Owner));
                    window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = true;
                    window.CreateGUI();
                    yield return null;
                    Assert.IsTrue(window.rootVisualElement.Q<ToolbarToggle>("simpleView").value);
                    Assert.IsEmpty(window.rootVisualElement.Q<MultiColumnListView>().Query<PropertyField>().ToList());
                }
            }
            finally
            {
                if (window != null) window.Close();
                if (hadPreference) EditorPrefs.SetBool(ComponentsTableWindow.SimpleViewPreferenceKey, previousPreference);
                else EditorPrefs.DeleteKey(ComponentsTableWindow.SimpleViewPreferenceKey);
                if (hadViews) EditorPrefs.SetString(ComponentsTableWindow.ViewsPreferenceKey, previousViews);
                else EditorPrefs.DeleteKey(ComponentsTableWindow.ViewsPreferenceKey);
                AssetDatabase.DeleteAsset(folder);
            }
            Assert.AreEqual(buffersBefore, Resources.FindObjectsOfTypeAll<ComponentEditBuffer>().Length,
                "Closing the window must release both visible and pooled buffers.");
        }

        private static int Amount(WeaponAsset asset) { asset.ComponentsContainer.TryGet(out Cost cost); return cost.Amount; }
        private static IEnumerator WaitFor(Func<bool> condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            var deadline = EditorApplication.timeSinceStartup + 5;
            while (!condition() && EditorApplication.timeSinceStartup < deadline) yield return null;
            Assert.IsTrue(condition(), "Expected recycled table state at line " + line);
        }
    }
}
