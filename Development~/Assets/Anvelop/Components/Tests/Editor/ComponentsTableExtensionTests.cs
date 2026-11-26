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
    public sealed class ComponentsTableExtensionTests
    {
        [Test]
        public void Registration_RejectsInvalidAndDuplicatePaths_AndDisposesIdempotently()
        {
            foreach (var path in new[] { "", "Selection", "/Sum", "Selection/", "Selection//Sum", " Selection/Sum" })
                Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.Register(path, _ => { }));
            Assert.Throws<ArgumentNullException>(() => ComponentsTableExtensions.Register("Tests/Null", null));
            Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.Register("File/Refresh", _ => { }));
            Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.Register("File/Refresh/Nested", _ => { }));
            foreach (var path in new[] { "File/Save current filter…", "View/Saved filters", "File/Copy selected rows as TSV", "File/Copy all visible rows as TSV", "Columns/Unpin all columns", "View/Theme", "Selection/Duplicate assets", "Selection/Rename…", "Selection/Delete assets…", "Selection/Math", "Selection/Math/Sum" })
                Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.Register(path, _ => { }));
            using (ComponentsTableExtensions.Register("Tests/Parent/Child", _ => { }))
                Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.Register("Tests/Parent", _ => { }));
            var registration = ComponentsTableExtensions.Register("Tests/Unique", _ => { });
            try { Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.Register("Tests/Unique", _ => { })); }
            finally { registration.Dispose(); }
            using (ComponentsTableExtensions.Register("Tests/Unique", _ => { }))
            {
                registration.Dispose();
                Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.Register("Tests/Unique", _ => { }));
            }
        }

        [Test]
        public void CellRegistration_ReservesBothMenus_AndDisposesOnlyItsOwnCommand()
        {
            foreach (var path in new[] { "", " ", "/Range", "Math/", "Math//Range", " Math/Range", "Math/ Range",
                "Math", "Math/Sum", "Math/Sum/Nested", "Copy", "Copy/Field values", "Sharing/Open source", "Edit component in Inspector" })
                Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.RegisterCellCommand(path, _ => { }));
            Assert.Throws<ArgumentNullException>(() => ComponentsTableExtensions.RegisterCellCommand("Tests/Null", null));
            using (ComponentsTableExtensions.Register("Selection/Tests/Shared", _ => { }))
                Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.RegisterCellCommand("Tests/Shared", _ => { }));
            var first = ComponentsTableExtensions.RegisterCellCommand("Tests/Reusable", _ => { });
            Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.Register("Selection/Tests/Reusable", _ => { }));
            Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.RegisterCellCommand("Tests/Reusable/Nested", _ => { }));
            first.Dispose(); first.Dispose();
            using (ComponentsTableExtensions.RegisterCellCommand("Tests/Reusable", _ => { }))
            {
                first.Dispose();
                Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.RegisterCellCommand("Tests/Reusable", _ => { }));
            }
        }

        [Test]
        public void ToolbarRegistration_RejectsInvalidIDsAndLabels_AndDisposesOnlyItsOwnRegistration()
        {
            foreach (var id in new[] { "", " ", " tests.button" })
                Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.RegisterToolbarButton(id, "Run", _ => { }));
            foreach (var label in new[] { "", " ", " Run" })
                Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.RegisterToolbarButton("tests.button", label, _ => { }));
            Assert.Throws<ArgumentNullException>(() => ComponentsTableExtensions.RegisterToolbarButton("tests.button", "Run", null));
            using (ComponentsTableExtensions.Register("Tests/SharedID", _ => { }))
            using (ComponentsTableExtensions.RegisterToolbarButton("Tests/SharedID", "Run", _ => { }))
                Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.RegisterToolbarButton("Tests/SharedID", "Other", _ => { }));
            var first = ComponentsTableExtensions.RegisterToolbarButton("tests.reused", "First", _ => { });
            first.Dispose(); first.Dispose();
            using (ComponentsTableExtensions.RegisterToolbarButton("tests.reused", "Second", _ => { }))
            {
                first.Dispose();
                Assert.Throws<ArgumentException>(() => ComponentsTableExtensions.RegisterToolbarButton("tests.reused", "Third", _ => { }));
            }
        }

        [UnityTest]
        public IEnumerator Toolbar_UpdatesAllWindows_OrdersButtons_AndKeepsCurrentContextAfterGUIRecreation()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            var folder = "Assets/ToolbarTest_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring(7));
            var rows = Enumerable.Range(0, 2).Select(index =>
            {
                var row = ScriptableObject.CreateInstance<WeaponAsset>(); row.ComponentsContainer.Add<Cost>().Amount = index;
                AssetDatabase.CreateAsset(row, folder + "/Row" + index + ".asset"); return row;
            }).ToArray();
            ComponentsTableWindow window = null, other = null; IDisposable inspect = null;
            ComponentsTableContext received = null;
            try
            {
                using (ComponentsTableExtensions.RegisterToolbarButton("tests.second", "Second", _ => { }, priority: 10))
                using (ComponentsTableExtensions.RegisterToolbarButton("tests.early", "Early", _ => { }, priority: 0))
                {
                    window = ToolbarWindow(rows[0], folder); other = ToolbarWindow(rows[0], folder);
                    yield return null; yield return null;
                    var search = window.rootVisualElement.Q<ToolbarSearchField>("assetFilter");
                    inspect = ComponentsTableExtensions.RegisterToolbarButton("tests.first", "Inspect", context => received = context,
                        context => context.SelectedAssets.Count > 0, 10, "Inspect selected assets");
                    yield return null; yield return null;
                    var group = window.rootVisualElement.Q("tableToolbarExtensions");
                    CollectionAssert.AreEqual(new[] { "Early", "Inspect", "Second" }, group.Children().Cast<Button>().Select(button => button.text));
                    Assert.AreSame(search, window.rootVisualElement.Q<ToolbarSearchField>("assetFilter"), "Registration must not rebuild built-in controls.");
                    var button = group.Q<Button>("tableToolbarButton:tests.first");
                    Assert.AreEqual("Inspect selected assets", button.tooltip);
                    AssertToolbarLayout(window);
                    var typeTools = window.rootVisualElement.Q("tableTypeTools");
                    var script = typeTools.Q<PopupField<MonoScript>>("assetType");
                    using (ComponentsTableExtensions.Register("Tests/Toolbar layout", _ => { }))
                    {
                        Assert.AreSame(typeTools, window.rootVisualElement.Q("tableTypeTools"));
                        Assert.AreSame(script, typeTools.Q<PopupField<MonoScript>>("assetType"), "Menu changes must preserve type controls.");
                        Assert.AreSame(typeTools, window.rootVisualElement.Q("tableMenuBar").Children().Last());
                    }
                    window.position = new Rect(80, 80, 800, 600);
                    yield return null; yield return null;
                    AssertToolbarLayout(window);
                    Assert.IsFalse(button.enabledSelf);
                    Assert.IsFalse(other.rootVisualElement.Q<Button>(button.name).enabledSelf);
                    window.rootVisualElement.Q<MultiColumnListView>().SetSelection(new[] { 1 });
                    Assert.IsTrue(button.enabledSelf);
                    Assert.IsFalse(other.rootVisualElement.Q<Button>(button.name).enabledSelf, "Each window has its own selection.");
                    ToolbarClick(button);
                    Assert.AreSame(window, received.Window); CollectionAssert.AreEqual(new[] { rows[1] }, received.SelectedAssets);
                    window.CreateGUI(); yield return null; yield return null;
                    button = window.rootVisualElement.Q<Button>("tableToolbarButton:tests.first");
                    Assert.IsTrue(button.enabledSelf, "GUI recreation keeps registration and selection.");
                    ToolbarClick(button); Assert.AreSame(window, received.Window);
                    inspect.Dispose(); inspect = null;
                    Assert.IsNull(window.rootVisualElement.Q<Button>("tableToolbarButton:tests.first"));
                    Assert.IsNull(other.rootVisualElement.Q<Button>("tableToolbarButton:tests.first"));
                }
                Assert.IsTrue(window.rootVisualElement.Q("tableToolbarExtensions").ClassListContains("acmp-hidden"));
                Assert.IsTrue(other.rootVisualElement.Q("tableToolbarExtensions").ClassListContains("acmp-hidden"));
            }
            finally
            {
                inspect?.Dispose(); if (window != null) window.Close(); if (other != null) other.Close();
                AssetDatabase.DeleteAsset(folder);
            }
        }

        private static ComponentsTableWindow ToolbarWindow(WeaponAsset asset, string folder)
        {
            var window = ScriptableObject.CreateInstance<ComponentsTableWindow>();
            using (var serialized = new SerializedObject(window))
            {
                serialized.FindProperty("_script").objectReferenceValue = MonoScript.FromScriptableObject(asset);
                serialized.FindProperty("_containerPath").stringValue = "_componentsContainer";
                serialized.FindProperty("_query").stringValue = folder;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            window.ShowUtility(); window.position = new Rect(80, 80, 1200, 600); window.CreateGUI();
            return window;
        }

        private static void ToolbarClick(Button button)
        {
#if UNITY_6000_6_OR_NEWER
            // Clickable no longer listens to synthetic MouseDown/MouseUp events in Unity 6.6.
            button.Focus();
            using (var evt = NavigationSubmitEvent.GetPooled()) { evt.target = button; button.SendEvent(evt); }
#else
            using (var evt = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
            using (var evt = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
#endif
        }

        private static void AssertToolbarLayout(ComponentsTableWindow window)
        {
            var root = window.rootVisualElement;
            var menu = root.Q("tableMenuBar");
            var tools = root.Q("tableTypeTools");
            var toolbar = root.Q("tableToolbar");
            var extensions = root.Q("tableToolbarExtensions");
            var simple = root.Q<ToolbarToggle>("simpleView");
            Assert.AreSame(menu, tools.parent);
            Assert.AreSame(tools, root.Q<PopupField<MonoScript>>("assetType").parent);
            Assert.AreSame(tools, root.Q<Button>("tableRefresh").parent);
            Assert.AreSame(toolbar, extensions.parent);
            Assert.AreSame(toolbar, simple.parent);
            Assert.IsNull(toolbar.Q<PopupField<MonoScript>>("assetType"));
            Assert.LessOrEqual(extensions.worldBound.xMax, simple.worldBound.xMin + 1, "Custom buttons precede Simple view.");
            Assert.Greater(tools.worldBound.xMin, menu.worldBound.center.x, "Script controls stay on the right.");
            Assert.LessOrEqual(tools.worldBound.xMax, menu.worldBound.xMax + 1, "Script controls fit the window.");
            Assert.LessOrEqual(simple.worldBound.xMax, toolbar.worldBound.xMax + 1, "Toolbar fits the window.");
        }

        [Test]
        public void CellApi_ReadsSharedNumbers_AndBatchEditsAreAtomicAndUndoable()
        {
            var a = ScriptableObject.CreateInstance<WeaponAsset>();
            var b = ScriptableObject.CreateInstance<WeaponAsset>();
            var source = ScriptableObject.CreateInstance<ComponentsAsset>();
            try
            {
                a.ComponentsContainer.Add<Cost>().Amount = 10;
                b.ComponentsContainer.Add<Cost>().Amount = 20;
                source.Container.Add<Cost>().Amount = 80;
                var cells = new[] { new ComponentTableCell(a, typeof(Cost), "_amount"), new ComponentTableCell(b, typeof(Cost), "_amount") };
                var context = new ComponentsTableContext(null, typeof(WeaponAsset), "_componentsContainer", new Object[] { a, b }, new Object[] { a, b }, new Object[] { a }, cells);
                Assert.IsTrue(context.SelectedCells[0].TryGetNumber(out var number));
                Assert.AreEqual(10, number);
                Assert.IsNotNull(context.SetSelectedValues(cell => cell.Owner == a ? 11 : -1));
                Assert.AreEqual(10, Amount(a)); Assert.AreEqual(20, Amount(b));
                Assert.IsNotNull(context.SetSelectedValues(_ => "wrong type"));
                Assert.IsNull(context.SetSelectedValues(cell => cell.TryGetValue(out var value) ? (int)value + 5 : 0));
                Assert.AreEqual(15, Amount(a)); Assert.AreEqual(25, Amount(b));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Assert.AreEqual(10, Amount(a)); Assert.AreEqual(20, Amount(b));
                Undo.PerformRedo();
                Assert.AreEqual(15, Amount(a)); Assert.AreEqual(25, Amount(b));
                ComponentEditorOperations.FromAsset(new Object[] { b }, "_componentsContainer", typeof(Cost), source, true, true);
                Assert.IsTrue(context.SelectedCells[1].TryGetNumber(out number)); Assert.AreEqual(80, number);
                Assert.IsFalse(context.SelectedCells[1].CanEdit);
                Assert.IsNotNull(context.SetSelectedValues(_ => 30));
                Assert.AreEqual(15, Amount(a)); Assert.AreEqual(80, Amount(b));
                source.Container.Remove<Cost>();
                Assert.IsFalse(context.SelectedCells[1].TryGetValue(out _));
            }
            finally { Object.DestroyImmediate(a); Object.DestroyImmediate(b); Object.DestroyImmediate(source); }
        }

        [Test]
        public void Menu_UsesCurrentWindowSelection_UpdatesOnRegistration_AndContainsFailures()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            var window = ScriptableObject.CreateInstance<ComponentsTableWindow>();
            var other = ScriptableObject.CreateInstance<ComponentsTableWindow>();
            var row = ScriptableObject.CreateInstance<WeaponAsset>();
            var path = "Tests/Nested/Inspect";
            ComponentsTableContext received = null;
            try
            {
                window.ShowUtility(); other.ShowUtility();
                window.CreateGUI(); other.CreateGUI();
                CollectionAssert.AreEqual(new[] { "File", "Edit", "Selection", "Columns", "View", "Tabs", "Validation", "Help" }, window.rootVisualElement.Q("tableMenuBar").Children().OfType<ToolbarMenu>().Select(menu => menu.text));
                var file = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:File").menu.MenuItems();
                CollectionAssert.AreEqual(new[] { "Refresh", "Save current filter…", "Export selected rows to TSV file…", "Export all visible rows to TSV file…", "Copy selected rows as TSV", "Copy all visible rows as TSV", "Import TSV from clipboard", "Import TSV file…" }, file.OfType<DropdownMenuAction>().Select(item => item.name));
                Assert.IsInstanceOf<DropdownMenuSeparator>(file[1]);
                Assert.IsInstanceOf<DropdownMenuSeparator>(file[3]);
                Assert.IsInstanceOf<DropdownMenuSeparator>(window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Edit").menu.MenuItems()[2]);
                var selection = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Selection").menu.MenuItems();
                Assert.IsInstanceOf<DropdownMenuSeparator>(selection[3]);
                Assert.IsInstanceOf<DropdownMenuSeparator>(selection[6]);
                CollectionAssert.AreEqual(new[] { "Visible columns…", "Unpin all columns", "Component order…" }, window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Columns").menu.MenuItems().OfType<DropdownMenuAction>().Select(item => item.name));
                var view = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:View").menu.MenuItems();
                Assert.IsTrue(view.OfType<DropdownMenuAction>().All(item => item.name == "Console" || item.name == "Saved filters" || item.name.StartsWith("Theme/")
                    || item.name.StartsWith("Zoom/") || item.name.StartsWith("Cell alignment/") || item.name.StartsWith("Texture size/") || item.name == "Texture size slider" || item.name == "Zoom slider"));
                var validation = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Validation").menu.MenuItems();
                CollectionAssert.AreEqual(new[] { "Show rows with missing required components", "Add missing required components to visible rows",
                    "Add missing required components to selected assets" }, validation.OfType<DropdownMenuAction>().Select(item => item.name));
                Assert.IsInstanceOf<DropdownMenuSeparator>(validation[1]);
                using (ComponentsTableExtensions.Register(path, context => received = context, context => context.SelectedAssets.Count > 0))
                {
                    var menu = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Tests");
                    Assert.IsNotNull(other.rootVisualElement.Q<ToolbarMenu>("tableMenu:Tests"));
                    Assert.AreEqual("Help", window.rootVisualElement.Q("tableMenuBar").Children().OfType<ToolbarMenu>().Last().text);
                    var action = menu.menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Nested/Inspect");
                    action.UpdateActionStatus(null);
                    Assert.AreEqual(DropdownMenuAction.Status.Disabled, action.status);
                    action.Execute(); Assert.IsNull(received);
                    // Selection changes after menu construction must reach both validation and execution.
                    using (var serialized = new SerializedObject(window))
                    {
                        var selected = serialized.FindProperty("_selected"); selected.arraySize = 1;
                        selected.GetArrayElementAtIndex(0).objectReferenceValue = row;
                        serialized.ApplyModifiedPropertiesWithoutUndo();
                    }
                    action.UpdateActionStatus(null);
                    Assert.AreEqual(DropdownMenuAction.Status.Normal, action.status);
                    action.Execute();
                    Assert.AreSame(window, received.Window);
                    CollectionAssert.AreEqual(new[] { row }, received.SelectedAssets);
                    Assert.IsEmpty(other.GetContext().SelectedAssets);
                    window.CreateGUI();
                    Assert.IsNotNull(window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Tests"), "GUI recreation must keep registered commands.");
                }
                Assert.IsNull(window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Tests"));
                Assert.IsNull(other.rootVisualElement.Q<ToolbarMenu>("tableMenu:Tests"));
                using (ComponentsTableExtensions.Register("Tests/Failure", _ => throw new InvalidOperationException("Extension probe")))
                {
                    LogAssert.Expect(LogType.Exception, "InvalidOperationException: Extension probe");
                    Assert.DoesNotThrow(() => window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Tests").menu.MenuItems().OfType<DropdownMenuAction>().Single().Execute());
                }
            }
            finally { window.Close(); other.Close(); Object.DestroyImmediate(row); }
        }

        private static int Amount(WeaponAsset asset) { asset.ComponentsContainer.TryGet(out Cost cost); return cost.Amount; }
    }
}
