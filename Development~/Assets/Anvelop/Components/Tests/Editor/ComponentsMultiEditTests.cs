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
    public sealed class MultiEditTestComponent : IComponent
    {
        public int amount;
        public string note;
        public Object reference;
        public List<int> numbers;
        [SerializeReference] public MultiEditNestedData nested;
    }

    [Serializable]
    public sealed class MultiEditNestedData
    {
        public int amount;
        public string note;
    }

    public sealed class ComponentsMultiEditTests
    {
        private WeaponAsset first;
        private WeaponAsset second;
        private Object[] Owners => new Object[] { first, second };
        private const string Path = "_componentsContainer";

        [SetUp]
        public void SetUp()
        {
            first = ScriptableObject.CreateInstance<WeaponAsset>();
            second = ScriptableObject.CreateInstance<WeaponAsset>();
            first.ComponentsContainer.Add<TempTitleLocalization>().Value = "first";
            second.ComponentsContainer.Add<View>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(first);
            Object.DestroyImmediate(second);
        }

        [Test]
        public void AddAndRemove_MatchByTypeAndUndoTogether()
        {
            first.ComponentsContainer.Add<Cost>().Amount = 15;
            ComponentEditorOperations.Add(Owners, Path, typeof(Cost));
            Assert.AreEqual(15, first.ComponentsContainer.Entries.OfType<Cost>().Single().Amount);
            Assert.AreEqual(0, second.ComponentsContainer.Entries.OfType<Cost>().Single().Amount);
            Undo.PerformUndo();
            Assert.IsTrue(first.ComponentsContainer.Has<Cost>());
            Assert.IsFalse(second.ComponentsContainer.Has<Cost>());
            Undo.PerformRedo();
            ComponentEditorOperations.Remove(Owners, Path, typeof(Cost));
            Assert.IsFalse(first.ComponentsContainer.Has<Cost>());
            Assert.IsFalse(second.ComponentsContainer.Has<Cost>());
            Assert.AreEqual("first", first.ComponentsContainer.Entries.OfType<TempTitleLocalization>().Single().Value);
            Assert.IsTrue(second.ComponentsContainer.Has<View>());
            Undo.PerformUndo();
            Assert.AreEqual(15, first.ComponentsContainer.Entries.OfType<Cost>().Single().Amount);
            Assert.IsTrue(second.ComponentsContainer.Has<Cost>());
        }

        [Test]
        public void Edit_PreservesOtherMixedFieldsListsAndObjectReferences()
        {
            var a = first.ComponentsContainer.Add<MultiEditTestComponent>();
            a.amount = 5; a.note = "first"; a.reference = first; a.numbers = new List<int> { 1, 2 };
            var b = second.ComponentsContainer.Add<MultiEditTestComponent>();
            b.amount = 8; b.note = "second"; b.reference = second; b.numbers = new List<int> { 3, 4, 5 };
            using (var session = new ComponentMultiEditSession(Owners, Path, typeof(MultiEditTestComponent)))
            {
                var amount = session.Property.FindPropertyRelative("amount");
                Assert.IsTrue(amount.hasMultipleDifferentValues);
                amount.intValue = 11;
                session.Commit();
                Assert.AreEqual(11, first.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().amount);
                Assert.AreEqual(11, second.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().amount);
                Assert.AreEqual("first", first.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().note);
                Assert.AreEqual("second", second.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().note);
                Assert.AreSame(first, first.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().reference);
                Assert.AreSame(second, second.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().reference);
                CollectionAssert.AreEqual(new[] { 3, 4, 5 }, second.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().numbers);
                session.Property.FindPropertyRelative("numbers").GetArrayElementAtIndex(0).intValue = 99;
                session.Commit();
                CollectionAssert.AreEqual(new[] { 99, 2 }, first.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().numbers);
                CollectionAssert.AreEqual(new[] { 99, 4, 5 }, second.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().numbers);
                Undo.PerformUndo();
                CollectionAssert.AreEqual(new[] { 1, 2 }, first.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().numbers);
                Undo.PerformUndo();
                Assert.AreEqual(5, first.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().amount);
                Assert.AreEqual(8, second.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().amount);
                Undo.PerformRedo();
                session.Sync();
                Assert.AreEqual(11, session.Property.FindPropertyRelative("amount").intValue);
                Assert.IsFalse(session.Property.FindPropertyRelative("amount").hasMultipleDifferentValues);
            }
        }

        [UnityTest]
        public IEnumerator Drawer_RepairsRequirementsOnlyWhereMissing()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            first.ComponentsContainer.Add<Cost>().Amount = 31;
            var profile = ScriptableObject.CreateInstance<ComponentRequirementsProfile>();
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/MultiRequirementsTest.asset");
            var window = ScriptableObject.CreateInstance<RequirementsDrawerTestWindow>();
            using (var serialized = new SerializedObject(profile))
            {
                serialized.FindProperty("_assetScript").objectReferenceValue = MonoScript.FromScriptableObject(first);
                var types = serialized.FindProperty("_requiredTypes");
                types.arraySize = 1;
                types.GetArrayElementAtIndex(0).stringValue = typeof(Cost).AssemblyQualifiedName;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.CreateAsset(profile, path);
            using (var serialized = new SerializedObject(Owners))
                try
                {
                    var property = serialized.FindProperty(Path);
                    property.isExpanded = true;
                    var ui = new ComponentsDrawer().CreatePropertyGUI(property);
                    window.rootVisualElement.Add(ui);
                    window.ShowUtility();
                    yield return new WaitForSecondsRealtime(0.15f);
                    var row = ui.Q(className: "acmp-required-missing-row");
                    Assert.IsNotNull(row);
                    Assert.AreEqual(0, row.parent.IndexOf(row));
                    StringAssert.Contains("1/2", row.Q<Label>(className: "acmp-badge").text);
                    Click(row.Q<Button>());
                    yield return new WaitForSecondsRealtime(0.15f);
                    Assert.IsNull(ui.Q(className: "acmp-required-missing-row"));
                    Assert.AreEqual(31, first.ComponentsContainer.Entries.OfType<Cost>().Single().Amount);
                    Assert.IsTrue(second.ComponentsContainer.Has<Cost>());
                    Undo.PerformUndo();
                    yield return new WaitForSecondsRealtime(0.15f);
                    Assert.IsFalse(second.ComponentsContainer.Has<Cost>());
                    Assert.IsNotNull(ui.Q(className: "acmp-required-missing-row"));
                }
                finally { window.Close(); AssetDatabase.DeleteAsset(path); }
        }

        [Test]
        public void Edit_NestedManagedFieldsPreserveOtherValues()
        {
            first.ComponentsContainer.Add<MultiEditTestComponent>().nested = new MultiEditNestedData { amount = 2, note = "first" };
            second.ComponentsContainer.Add<MultiEditTestComponent>().nested = new MultiEditNestedData { amount = 9, note = "second" };
            using (var session = new ComponentMultiEditSession(Owners, Path, typeof(MultiEditTestComponent)))
            {
                var field = session.Property.FindPropertyRelative("nested.amount");
                Assert.IsTrue(field.hasMultipleDifferentValues);
                field.intValue = 20;
                session.Commit();
                Assert.AreEqual(20, first.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().nested.amount);
                Assert.AreEqual(20, second.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().nested.amount);
                Assert.AreEqual("second", second.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().nested.note);
            }
        }

        [Test]
        public void Edit_CanSetMixedFieldToFirstObjectsExistingValue()
        {
            first.ComponentsContainer.Add<Cost>().Amount = 5;
            second.ComponentsContainer.Add<Cost>().Amount = 8;
            using (var session = new ComponentMultiEditSession(Owners, Path, typeof(Cost)))
            {
                session.Property.FindPropertyRelative("_amount").intValue = 5;
                session.Commit();
                Assert.AreEqual(5, second.ComponentsContainer.Entries.OfType<Cost>().Single().Amount);
            }
        }

        [UnityTest]
        public IEnumerator Drawer_ActuallyEditsMixedValuesAndFillsPartialComponents()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            var firstData = first.ComponentsContainer.Add<MultiEditTestComponent>();
            firstData.amount = 5; firstData.note = "first";
            var secondData = second.ComponentsContainer.Add<MultiEditTestComponent>();
            secondData.amount = 8; secondData.note = "second";
            var window = ScriptableObject.CreateInstance<RequirementsDrawerTestWindow>();
            using (var serialized = new SerializedObject(Owners))
            {
                try
                {
                    var property = serialized.FindProperty(Path);
                    property.isExpanded = true;
                    var ui = new ComponentsDrawer().CreatePropertyGUI(property);
                    window.rootVisualElement.Add(ui);
                    window.ShowUtility();
                    yield return new WaitForSecondsRealtime(0.15f);
                    var row = ui.Query<VisualElement>(className: "acmp-row").ToList().Single(item => item.userData as Type == typeof(MultiEditTestComponent));
                    row.Q<Foldout>().value = true;
                    yield return new WaitForSecondsRealtime(0.15f);
                    var amount = row.Q<IntegerField>();
                    Assert.IsNotNull(amount);
                    Assert.IsTrue(amount.enabledInHierarchy, "The user must be able to type in the component field.");
                    Assert.IsTrue(amount.showMixedValue);
                    amount.value = 27;
                    yield return new WaitForSecondsRealtime(0.15f);
                    Assert.AreEqual(27, first.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().amount);
                    Assert.AreEqual(27, second.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().amount);
                    Assert.AreEqual("second", second.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().note);
                    Assert.IsNotNull(row.panel, "Editing a value should preserve the row and keyboard focus.");
                    Undo.PerformUndo();
                    yield return new WaitForSecondsRealtime(0.15f);
                    Assert.AreEqual(5, first.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().amount);
                    Assert.AreEqual(8, second.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().amount);
                    row = ui.Query<VisualElement>(className: "acmp-row").ToList().Single(item => item.userData as Type == typeof(MultiEditTestComponent));
                    row.Q<Foldout>().value = true;
                    yield return new WaitForSecondsRealtime(0.15f);
                    amount = row.Q<IntegerField>();
                    Assert.IsTrue(amount.showMixedValue);
                    amount.value = 5;
                    yield return new WaitForSecondsRealtime(0.15f);
                    Assert.AreEqual(5, second.ComponentsContainer.Entries.OfType<MultiEditTestComponent>().Single().amount);
                    var partial = ui.Query<VisualElement>(className: "acmp-row").ToList().Single(item => item.userData as Type == typeof(TempTitleLocalization));
                    Click(partial.Query<Button>().ToList().Single(button => button.text == "Add"));
                    yield return new WaitForSecondsRealtime(0.15f);
                    Assert.AreEqual("first", first.ComponentsContainer.Entries.OfType<TempTitleLocalization>().Single().Value);
                    Assert.IsTrue(second.ComponentsContainer.Has<TempTitleLocalization>());
                }
                finally { window.Close(); }
            }
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<ComponentEditBuffer>(), "Detached drawers must release temporary buffers.");
        }

        [UnityTest]
        public IEnumerator Inspector_KeyboardEditUpdatesOneHundredAssetsAndSupportsUndo()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            var folderName = "MultiEditKeyboardTest_" + Guid.NewGuid().ToString("N");
            var folder = "Assets/" + folderName;
            AssetDatabase.CreateFolder("Assets", folderName);
            var assets = new List<WeaponAsset>();
            RequirementsDrawerTestWindow window = null;
            UnityEditor.Editor editor = null;
            try
            {
                for (var i = 0; i < 100; i++)
                {
                    var asset = ScriptableObject.CreateInstance<WeaponAsset>();
                    asset.ComponentsContainer.Add<Cost>().Amount = i;
                    asset.ComponentsContainer.Add<TempTitleLocalization>().Value = "weapon_" + i;
                    if (i % 2 == 0) asset.ComponentsContainer.Add<View>();
                    AssetDatabase.CreateAsset(asset, folder + "/Weapon" + i + ".asset");
                    assets.Add(asset);
                }
                editor = UnityEditor.Editor.CreateEditor(assets.ToArray());
                editor.serializedObject.FindProperty(Path).isExpanded = true;
                window = ScriptableObject.CreateInstance<RequirementsDrawerTestWindow>();
                var inspector = new InspectorElement(editor);
                window.rootVisualElement.Add(inspector);
                window.ShowUtility();
                VisualElement row = null;
                var deadline = EditorApplication.timeSinceStartup + 5;
                while (row == null && EditorApplication.timeSinceStartup < deadline)
                {
                    yield return null;
                    row = inspector.Query<VisualElement>(className: "acmp-row").ToList()
                        .FirstOrDefault(item => item.userData as Type == typeof(Cost));
                }
                Assert.IsNotNull(row, "The normal Inspector must display the multi-selection drawer.");
                row.Q<Foldout>().value = true;
                IntegerField amount = null;
                while (amount == null && EditorApplication.timeSinceStartup < deadline)
                {
                    yield return null;
                    amount = row.Q<IntegerField>();
                }
                Assert.IsNotNull(amount);
                Assert.IsTrue(amount.enabledInHierarchy, "The field must accept user input, not just programmatic assignments.");
                Assert.IsTrue(amount.showMixedValue);
                amount.isDelayed = true;
                amount.Focus();
                amount.SelectAll();
                yield return null;
                var input = amount.panel.focusController.focusedElement as VisualElement;
                Assert.IsTrue(input == amount || amount.Contains(input), "Keyboard focus must be inside the amount field.");
                SendKey(input, KeyCode.Alpha4, '4');
                SendKey(input, KeyCode.Alpha2, '2');
                SendKey(input, KeyCode.Return, '\n');
                deadline = EditorApplication.timeSinceStartup + 5;
                while (assets.Any(asset => asset.ComponentsContainer.Entries.OfType<Cost>().Single().Amount != 42)
                    && EditorApplication.timeSinceStartup < deadline) yield return null;
                for (var i = 0; i < assets.Count; i++)
                {
                    Assert.AreEqual(42, assets[i].ComponentsContainer.Entries.OfType<Cost>().Single().Amount, "Asset " + i);
                    Assert.AreEqual("weapon_" + i, assets[i].ComponentsContainer.Entries.OfType<TempTitleLocalization>().Single().Value);
                }
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                for (var i = 0; i < assets.Count; i++)
                    Assert.AreEqual(i, assets[i].ComponentsContainer.Entries.OfType<Cost>().Single().Amount, "Undo asset " + i);
                Undo.PerformRedo();
                Assert.IsTrue(assets.All(asset => asset.ComponentsContainer.Entries.OfType<Cost>().Single().Amount == 42));
                foreach (var asset in assets) AssetDatabase.SaveAssetIfDirty(asset);
            }
            finally
            {
                if (window != null) window.Close();
                if (editor != null) Object.DestroyImmediate(editor);
                AssetDatabase.DeleteAsset(folder);
            }
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<ComponentEditBuffer>());
        }

        private static void SendKey(VisualElement input, KeyCode key, char character)
        {
            using (var evt = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = key, character = character }))
                input.SendEvent(evt);
            using (var evt = KeyUpEvent.GetPooled(new Event { type = EventType.KeyUp, keyCode = key, character = character }))
                input.SendEvent(evt);
        }

        [UnityTest]
        public IEnumerator Picker_AddsOnlyToObjectsWhereTypeIsAbsent()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            first.ComponentsContainer.Add<Cost>().Amount = 13;
            using (var serialized = new SerializedObject(Owners)) ComponentPickerWindow.Show(serialized, Path);
            var window = EditorWindow.GetWindow<ComponentPickerWindow>();
            try
            {
                yield return new WaitForSecondsRealtime(0.15f);
                var list = window.rootVisualElement.Q<ListView>();
                list.selectedIndex = list.itemsSource.IndexOf(typeof(Cost));
                var button = window.rootVisualElement.Query<Button>().ToList().Single(item => item.text == "Add Component");
                Assert.IsTrue(button.enabledInHierarchy);
                Click(button);
                yield return null;
                Assert.AreEqual(13, first.ComponentsContainer.Entries.OfType<Cost>().Single().Amount);
                Assert.IsTrue(second.ComponentsContainer.Has<Cost>());
            }
            finally { if (window != null) window.Close(); }
        }

        [Test]
        public void PrefabInstances_EditTogetherWithoutChangingSourceAndUndoTogether()
        {
            var root = new GameObject("MultiEditPrefabTest");
            var behaviour = root.AddComponent<WeaponBehaviour>();
            behaviour.ComponentsContainer.Add<Cost>().Amount = 7;
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/MultiEditPrefabTest.prefab");
            GameObject a = null, b = null;
            try
            {
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                a = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                b = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                var firstBehaviour = a.GetComponent<WeaponBehaviour>();
                var secondBehaviour = b.GetComponent<WeaponBehaviour>();
                using (var session = new ComponentMultiEditSession(new Object[] { firstBehaviour, secondBehaviour }, Path, typeof(Cost)))
                {
                    session.Property.FindPropertyRelative("_amount").intValue = 19;
                    session.Commit();
                }
                Assert.AreEqual(19, firstBehaviour.ComponentsContainer.Entries.OfType<Cost>().Single().Amount);
                Assert.AreEqual(19, secondBehaviour.ComponentsContainer.Entries.OfType<Cost>().Single().Amount);
                Assert.AreEqual(7, prefab.GetComponent<WeaponBehaviour>().ComponentsContainer.Entries.OfType<Cost>().Single().Amount);
                Assert.IsTrue(PrefabUtility.HasPrefabInstanceAnyOverrides(a, false));
                Assert.IsTrue(PrefabUtility.HasPrefabInstanceAnyOverrides(b, false));
                Undo.PerformUndo();
                Assert.AreEqual(7, firstBehaviour.ComponentsContainer.Entries.OfType<Cost>().Single().Amount);
                Assert.AreEqual(7, secondBehaviour.ComponentsContainer.Entries.OfType<Cost>().Single().Amount);
                Undo.PerformRedo();
                Assert.AreEqual(19, secondBehaviour.ComponentsContainer.Entries.OfType<Cost>().Single().Amount);
            }
            finally
            {
                if (a != null) Object.DestroyImmediate(a);
                if (b != null) Object.DestroyImmediate(b);
                Object.DestroyImmediate(root);
                AssetDatabase.DeleteAsset(path);
            }
        }

        private static void Click(Button button)
        {
            using (var evt = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
            using (var evt = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
        }
    }
}
