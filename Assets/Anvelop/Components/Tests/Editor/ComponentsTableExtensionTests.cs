using System;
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
            foreach (var path in new[] { "File/Export selected rows as TSV", "File/Export all visible rows as TSV", "Columns/Unpin all columns", "View/Theme" })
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
        public void CellApi_ReadsSharedNumbers_AndBatchEditsAreAtomicAndUndoable()
        {
            var a = ScriptableObject.CreateInstance<WeaponAsset>();
            var b = ScriptableObject.CreateInstance<WeaponAsset>();
            var source = ScriptableObject.CreateInstance<ComponentsAsset>();
            try
            {
                a.Components.Add<Cost>().Amount = 10;
                b.Components.Add<Cost>().Amount = 20;
                source.Container.Add<Cost>().Amount = 80;
                var cells = new[] { new ComponentTableCell(a, typeof(Cost), "_amount"), new ComponentTableCell(b, typeof(Cost), "_amount") };
                var context = new ComponentsTableContext(null, typeof(WeaponAsset), "_components", new Object[] { a, b }, new Object[] { a, b }, new Object[] { a }, cells);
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
                ComponentEditorOperations.FromAsset(new Object[] { b }, "_components", typeof(Cost), source, true, true);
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
                CollectionAssert.AreEqual(new[] { "File", "Edit", "Selection", "Columns", "View", "Validation", "Help" }, window.rootVisualElement.Q("tableMenuBar").Children().Cast<ToolbarMenu>().Select(menu => menu.text));
                var file = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:File").menu.MenuItems();
                CollectionAssert.AreEqual(new[] { "Refresh", "Export selected rows as TSV", "Export all visible rows as TSV" }, file.OfType<DropdownMenuAction>().Select(item => item.name));
                Assert.IsInstanceOf<DropdownMenuSeparator>(file[1]);
                Assert.IsInstanceOf<DropdownMenuSeparator>(window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Edit").menu.MenuItems()[2]);
                var selection = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Selection").menu.MenuItems();
                Assert.IsInstanceOf<DropdownMenuSeparator>(selection[3]);
                Assert.IsInstanceOf<DropdownMenuSeparator>(selection[6]);
                CollectionAssert.AreEqual(new[] { "Unpin all columns" }, window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Columns").menu.MenuItems().OfType<DropdownMenuAction>().Select(item => item.name));
                var view = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:View").menu.MenuItems();
                Assert.IsTrue(view.OfType<DropdownMenuAction>().All(item => item.name.StartsWith("Theme/")));
                var validation = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Validation").menu.MenuItems();
                CollectionAssert.AreEqual(new[] { "Show rows with missing required components", "Add missing required components to visible rows",
                    "Add missing required components to selected assets" }, validation.OfType<DropdownMenuAction>().Select(item => item.name));
                Assert.IsInstanceOf<DropdownMenuSeparator>(validation[1]);
                using (ComponentsTableExtensions.Register(path, context => received = context, context => context.SelectedAssets.Count > 0))
                {
                    var menu = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Tests");
                    Assert.IsNotNull(other.rootVisualElement.Q<ToolbarMenu>("tableMenu:Tests"));
                    Assert.AreEqual("Help", window.rootVisualElement.Q("tableMenuBar").Children().Cast<ToolbarMenu>().Last().text);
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

        private static int Amount(WeaponAsset asset) { asset.Components.TryGet(out Cost cost); return cost.Amount; }
    }
}
