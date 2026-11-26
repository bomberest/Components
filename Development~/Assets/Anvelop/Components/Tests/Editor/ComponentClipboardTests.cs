using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Anvelop.Components.Editor;
using Anvelop.Components.Samples;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Tests
{
    public sealed class ComponentClipboardTests
    {
        private string folder;
        private string previousClipboard;
        private WeaponAsset[] assets;
        private readonly List<RequirementsDrawerTestWindow> windows = new List<RequirementsDrawerTestWindow>();
        private readonly List<SerializedObject> serialized = new List<SerializedObject>();

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics.");
            previousClipboard = EditorGUIUtility.systemCopyBuffer;
            var name = "ComponentClipboardTest_" + Guid.NewGuid().ToString("N");
            folder = "Assets/" + name;
            AssetDatabase.CreateFolder("Assets", name);
            assets = Enumerable.Range(0, 3).Select(index =>
            {
                var asset = ScriptableObject.CreateInstance<WeaponAsset>();
                AssetDatabase.CreateAsset(asset, folder + "/Object" + index + ".asset");
                return asset;
            }).ToArray();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var window in windows) if (window != null) window.Close();
            windows.Clear();
            foreach (var value in serialized) value.Dispose();
            serialized.Clear();
            EditorGUIUtility.systemCopyBuffer = previousClipboard;
            AssetDatabase.DeleteAsset(folder);
        }

        [UnityTest]
        public IEnumerator Inspector_CopyPasteUsesSnapshotAndPreservesReferencesAndUndo()
        {
            var original = assets[0].ComponentsContainer.Add<SharedPreviewComponent>();
            original.weight = 12;
            original.text = "Copied text";
            original.color = Color.cyan;
            original.asset = assets[2];
            original.values = new[] { 1, 2, 3 };
            original.nested = new SharedPreviewNested { threshold = 2.5f };
            assets[1].ComponentsContainer.Add<TempTitleLocalization>().Value = "Keep this component";
            var source = Inspector(assets[0]);
            var target = Inspector(assets[1]);
            yield return WaitFor(() => Row(source, typeof(SharedPreviewComponent))?.worldBound.width > 0);
            var copyMenu = Menu(Row(source, typeof(SharedPreviewComponent)));
            Assert.AreEqual(1, copyMenu.MenuItems().OfType<DropdownMenuAction>().Count(action => action.name == "Copy component"));
            Execute(copyMenu, "Copy component");
            Assert.AreEqual(typeof(SharedPreviewComponent), ComponentTableClipboard.Decode(EditorGUIUtility.systemCopyBuffer).Type);
            original.weight = 99;
            original.values[0] = 99;
            Execute(Menu(target.Q<Foldout>(className: "acmp-container")), "Paste component");
            yield return WaitFor(() => assets[1].ComponentsContainer.Has<SharedPreviewComponent>());
            var pasted = Component(assets[1]);
            Assert.AreEqual(12, pasted.weight);
            Assert.AreEqual("Copied text", pasted.text);
            Assert.AreEqual(Color.cyan, pasted.color);
            Assert.AreSame(assets[2], pasted.asset);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, pasted.values);
            Assert.AreEqual(2.5f, pasted.nested.threshold);
            Assert.AreNotSame(original, pasted);
            Assert.AreNotSame(original.values, pasted.values);
            Assert.AreEqual("Keep this component", assets[1].ComponentsContainer.Entries.OfType<TempTitleLocalization>().Single().Value);
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            yield return WaitFor(() => !assets[1].ComponentsContainer.Has<SharedPreviewComponent>());
            Assert.AreEqual(1, assets[1].ComponentsContainer.Count);
            Undo.PerformRedo();
            yield return WaitFor(() => assets[1].ComponentsContainer.Has<SharedPreviewComponent>());
            Assert.AreSame(assets[2], Component(assets[1]).asset);
            Assert.AreEqual(12, Component(assets[1]).weight);
        }

        [UnityTest]
        public IEnumerator MultiSelection_PastesToEmptyAndExistingEntries_RejectsMixedCopyAndReadOnlyTargets()
        {
            assets[0].ComponentsContainer.Add<Cost>().Amount = 70;
            assets[1].ComponentsContainer.Add<Cost>().Amount = 10;
            assets[2].ComponentsContainer.Add<TempTitleLocalization>().Value = "Unrelated";
            var source = Inspector(assets[0]);
            var target = Inspector(assets[1], assets[2]);
            yield return WaitFor(() => Row(source, typeof(Cost))?.worldBound.width > 0);
            Execute(Menu(Row(source, typeof(Cost))), "Copy component");
            Execute(Menu(target.Q<Foldout>(className: "acmp-container")), "Paste component");
            yield return WaitFor(() => Cost(assets[1]) == 70 && Cost(assets[2]) == 70);
            Assert.AreEqual(1, assets[1].ComponentsContainer.Count);
            Assert.AreEqual(2, assets[2].ComponentsContainer.Count);
            Assert.AreNotSame(assets[1].ComponentsContainer.Entries.OfType<Cost>().Single(), assets[2].ComponentsContainer.Entries.OfType<Cost>().Single());
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            Assert.AreEqual(10, Cost(assets[1]));
            Assert.IsFalse(assets[2].ComponentsContainer.Has<Cost>());
            Undo.PerformRedo();
            yield return WaitFor(() => Row(target, typeof(Cost)) != null);
            var menu = Menu(Row(target, typeof(Cost)));
            Assert.AreEqual(DropdownMenuAction.Status.Normal, Action(menu, "Copy component").status);
            assets[2].ComponentsContainer.Entries.OfType<Cost>().Single().Amount = 71;
            var clipboard = EditorGUIUtility.systemCopyBuffer;
            Assert.AreEqual(DropdownMenuAction.Status.Disabled, Action(Menu(Row(target, typeof(Cost))), "Copy component").status);
            Assert.AreEqual(clipboard, EditorGUIUtility.systemCopyBuffer);
            assets[2].hideFlags |= HideFlags.NotEditable;
            try
            {
                Assert.AreEqual(DropdownMenuAction.Status.Disabled, Action(Menu(target.Q<Foldout>(className: "acmp-container")), "Paste component").status);
                var payload = ComponentTableClipboard.Decode(clipboard);
                Assert.IsNotNull(payload.Paste(new Object[] { assets[1], assets[2] }, "_componentsContainer", typeof(Cost), false));
                Assert.AreEqual(70, Cost(assets[1]));
                Assert.AreEqual(71, Cost(assets[2]));
            }
            finally { assets[2].hideFlags &= ~HideFlags.NotEditable; }
        }

        [UnityTest]
        public IEnumerator Inspector_SharedCopyIsLocal_AndTableReferenceClipboardCanBePasted()
        {
            var shared = ScriptableObject.CreateInstance<ComponentsAsset>();
            shared.Container.Add<Cost>().Amount = 80;
            AssetDatabase.CreateAsset(shared, folder + "/Shared.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[0] }, "_componentsContainer", typeof(Cost), shared, true);
            assets[1].ComponentsContainer.Add<Cost>().Amount = 10;
            var source = Inspector(assets[0]);
            var target = Inspector(assets[1]);
            yield return WaitFor(() => Row(source, typeof(Cost))?.worldBound.width > 0);
            Execute(Menu(Row(source, typeof(Cost))), "Copy component");
            Assert.IsFalse(ComponentTableClipboard.Decode(EditorGUIUtility.systemCopyBuffer).shared);
            Execute(Menu(Row(target, typeof(Cost))), "Paste component values");
            Assert.AreEqual(80, Cost(assets[1]));
            Assert.IsFalse(IsShared(assets[1]));
            ((Cost)shared.Container.FindLocal(typeof(Cost))).Amount = 90;
            Assert.AreEqual(80, Cost(assets[1]));
            EditorGUIUtility.systemCopyBuffer = ComponentTableClipboard.Capture(new ComponentTableCell(shared, typeof(Cost), "_amount"), "_componentsContainer", true).Encode();
            Execute(Menu(target.Q<Foldout>(className: "acmp-container")), "Paste component");
            Assert.IsTrue(IsShared(assets[1]));
            Assert.AreEqual(90, Cost(assets[1]));
            Execute(Menu(target.Q<Foldout>(className: "acmp-container")), "Paste as local copy");
            Assert.IsFalse(IsShared(assets[1]));
            Assert.AreEqual(90, Cost(assets[1]));
            Assert.AreEqual(90, ((Cost)shared.Container.FindLocal(typeof(Cost))).Amount);
        }

        [Test]
        public void InvalidClipboardAndWrongTypeCannotChangeComponents()
        {
            assets[0].ComponentsContainer.Add<Cost>().Amount = 10;
            var messages = new List<string>();
            EditorGUIUtility.systemCopyBuffer = "ANVELOP_COMPONENT_V1\n{\"typeName\":\"[invalid type\"}";
            var menu = new DropdownMenu();
            Assert.DoesNotThrow(() => ComponentClipboardActions.AppendMenu(menu, new Object[] { assets[0] }, "_componentsContainer", null, messages.Add));
            Assert.AreEqual(DropdownMenuAction.Status.Disabled, Action(menu, "Paste component").status);
            EditorGUIUtility.systemCopyBuffer = new ComponentTableClipboard { typeName = typeof(Cost).AssemblyQualifiedName, snapshot = "invalid json" }.Encode();
            menu = new DropdownMenu();
            ComponentClipboardActions.AppendMenu(menu, new Object[] { assets[0] }, "_componentsContainer", null, messages.Add);
            Action(menu, "Paste component").Execute();
            Assert.AreEqual(10, Cost(assets[0]));
            Assert.IsTrue(messages.Last().Contains("invalid"));
            EditorGUIUtility.systemCopyBuffer = ComponentTableClipboard.Capture(assets[0], "_componentsContainer", typeof(Cost)).Encode();
            menu = new DropdownMenu();
            ComponentClipboardActions.AppendMenu(menu, new Object[] { assets[0] }, "_componentsContainer", typeof(TempTitleLocalization), messages.Add);
            Assert.AreEqual(DropdownMenuAction.Status.Disabled, Action(menu, "Paste component values").status);
            Assert.IsFalse(assets[0].ComponentsContainer.Has<TempTitleLocalization>());
        }

        private VisualElement Inspector(params Object[] owners)
        {
            var value = new SerializedObject(owners);
            serialized.Add(value);
            var property = value.FindProperty("_componentsContainer");
            property.isExpanded = true;
            var root = new ComponentsDrawer().CreatePropertyGUI(property);
            var window = ScriptableObject.CreateInstance<RequirementsDrawerTestWindow>();
            windows.Add(window);
            window.rootVisualElement.Add(root);
            window.ShowUtility();
            return root;
        }

        private static VisualElement Row(VisualElement root, Type type) => root.Query<VisualElement>(className: "acmp-row").ToList()
            .FirstOrDefault(row => row.tooltip?.StartsWith(type.FullName, StringComparison.Ordinal) == true);
        private static SharedPreviewComponent Component(WeaponAsset asset) => asset.ComponentsContainer.Entries.OfType<SharedPreviewComponent>().Single();
        private static int Cost(WeaponAsset asset) => asset.ComponentsContainer.Entries.OfType<Cost>().Single().Amount;
        private static bool IsShared(WeaponAsset asset)
        {
            using (var value = new SerializedObject(asset))
                return ComponentEditorOperations.Find(value.FindProperty("_componentsContainer"), typeof(Cost)).managedReferenceValue is SharedComponentReference;
        }
        private static DropdownMenu Menu(VisualElement element)
        {
            var menu = new DropdownMenu();
            using (var trigger = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 1, mousePosition = element.worldBound.center }))
            using (var populate = ContextualMenuPopulateEvent.GetPooled(trigger, menu, element, null))
            {
                populate.PreventDefault();
                element.SendEvent(populate);
            }
            return menu;
        }
        private static DropdownMenuAction Action(DropdownMenu menu, string name)
        {
            var action = menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == name);
            action.UpdateActionStatus(null);
            return action;
        }
        private static void Execute(DropdownMenu menu, string name)
        {
            var action = Action(menu, name);
            Assert.AreEqual(DropdownMenuAction.Status.Normal, action.status);
            action.Execute();
        }
        private static IEnumerator WaitFor(Func<bool> condition)
        {
            var deadline = EditorApplication.timeSinceStartup + 5;
            while (!condition() && EditorApplication.timeSinceStartup < deadline) yield return null;
            Assert.IsTrue(condition());
        }
    }
}
