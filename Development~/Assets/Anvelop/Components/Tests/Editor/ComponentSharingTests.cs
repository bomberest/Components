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
    public sealed class ComponentSharingTests
    {
        private ComponentsAsset source;
        private WeaponAsset first;
        private WeaponAsset second;
        private ComponentsAsset previousDefaults;
        private string folder;
        private Object[] Owners => new Object[] { first, second };
        private const string Path = "_componentsContainer";

        [SetUp]
        public void SetUp()
        {
            folder = "Assets/SharedTest_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring(7));
            source = ScriptableObject.CreateInstance<ComponentsAsset>();
            source.Container.Add<Cost>().Amount = 25;
            AssetDatabase.CreateAsset(source, folder + "/Source.asset");
            first = ScriptableObject.CreateInstance<WeaponAsset>();
            second = ScriptableObject.CreateInstance<WeaponAsset>();
            AssetDatabase.CreateAsset(first, folder + "/First.asset");
            AssetDatabase.CreateAsset(second, folder + "/Second.asset");
            previousDefaults = ComponentDefaults.instance.Preset;
            ComponentDefaults.instance.SetPreset(null);
        }

        [TearDown]
        public void TearDown()
        {
            ComponentDefaults.instance.SetPreset(previousDefaults);
            AssetDatabase.DeleteAsset(folder);
        }

        [Test]
        public void Defaults_CreateIndependentNestedCopiesAndKeepObjectReferences()
        {
            var template = source.Container.Add<MultiEditTestComponent>();
            template.amount = 15;
            template.reference = source;
            template.numbers = new List<int> { 1, 2 };
            template.nested = new MultiEditNestedData { amount = 7, note = "default" };
            ComponentDefaults.instance.SetPreset(source);
            ComponentEditorOperations.Add(Owners, Path, typeof(MultiEditTestComponent));
            first.ComponentsContainer.TryGet(out MultiEditTestComponent a);
            second.ComponentsContainer.TryGet(out MultiEditTestComponent b);
            Assert.AreEqual(15, a.amount);
            Assert.AreSame(source, a.reference);
            Assert.AreNotSame(template, a);
            Assert.AreNotSame(a, b);
            a.numbers[0] = 90; a.nested.amount = 80;
            Assert.AreEqual(1, b.numbers[0]);
            Assert.AreEqual(7, template.nested.amount);
            Assert.AreEqual(7, b.nested.amount);
            ComponentEditorOperations.Add(Owners, Path, typeof(TempTitleLocalization));
            Assert.IsTrue(first.ComponentsContainer.Has<TempTitleLocalization>(), "Types absent from a preset still use constructor defaults.");
        }

        [Test]
        public void Runtime_ResolvesLiveSourceAndReplacementWithoutDuplicates()
        {
            var container = new ComponentsContainer();
            container.AddReference(source, typeof(Cost));
            var view = container.Items;
            container.TryGet(out Cost shared);
            Assert.AreSame(source.Container.FindLocal(typeof(Cost)), shared);
            Assert.AreSame(shared, view[0]);
            shared.Amount = 40;
            Assert.AreEqual(40, ((Cost)view[0]).Amount);
            Assert.Throws<InvalidOperationException>(() => container.Add<Cost>());
            Assert.Throws<InvalidOperationException>(() => container.AddReference(source, typeof(Cost)));
            source.Container.Remove<Cost>();
            Assert.IsFalse(container.TryGet<Cost>(out _));
            Assert.IsNull(view[0]);
            source.Container.Add<Cost>().Amount = 60;
            Assert.AreEqual(60, ((Cost)view[0]).Amount);
            Assert.IsTrue(container.Remove<Cost>());
            Assert.AreEqual(0, container.Count);
        }

        [Test]
        public void ReferenceChainsAndSelfReferencesAreRejectedBeforeMutation()
        {
            var other = ScriptableObject.CreateInstance<ComponentsAsset>();
            try
            {
                other.Container.AddReference(source, typeof(Cost));
                Assert.Throws<ArgumentException>(() => new ComponentsContainer().AddReference(other, typeof(Cost)));
                Assert.Throws<InvalidOperationException>(() => ComponentEditorOperations.FromAsset(
                    new Object[] { source }, Path, typeof(Cost), source, true, true));
                Assert.AreEqual(25, ((Cost)source.Container.FindLocal(typeof(Cost))).Amount);
            }
            finally { Object.DestroyImmediate(other); }
        }

        [Test]
        public void References_SurviveSerializationAndResolveRequirements()
        {
            ComponentEditorOperations.FromAsset(Owners, Path, typeof(Cost), source, true);
            AssetDatabase.SaveAssets();
            var path = AssetDatabase.GetAssetPath(first);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            first = AssetDatabase.LoadAssetAtPath<WeaponAsset>(path);
            first.ComponentsContainer.TryGet(out Cost cost);
            Assert.AreSame(source.Container.FindLocal(typeof(Cost)), cost);
            var profile = ScriptableObject.CreateInstance<ComponentRequirementsProfile>();
            try
            {
                using (var so = new SerializedObject(profile))
                {
                    so.FindProperty("_assetScript").objectReferenceValue = MonoScript.FromScriptableObject(first);
                    var types = so.FindProperty("_requiredTypes"); types.arraySize = 1;
                    types.GetArrayElementAtIndex(0).stringValue = typeof(Cost).AssemblyQualifiedName;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                Assert.IsTrue(ComponentRequirementsValidator.Validate(profile, first).IsValid);
                source.Container.Remove<Cost>();
                var result = ComponentRequirementsValidator.Validate(profile, first);
                Assert.Contains(typeof(Cost), result.Missing);
                Assert.IsTrue(result.Errors.Any(error => error.Contains("Broken shared")));
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [Test]
        public void ReplaceDetachAndRemove_AreUndoableAndNeverChangeSource()
        {
            first.ComponentsContainer.Add<Cost>().Amount = 7;
            second.ComponentsContainer.Add<Cost>().Amount = 8;
            ComponentEditorOperations.FromAsset(Owners, Path, typeof(Cost), source, true, true);
            Assert.AreEqual(25, Amount(first));
            Undo.PerformUndo();
            Assert.AreEqual(7, Amount(first)); Assert.AreEqual(8, Amount(second));
            Undo.PerformRedo();
            ComponentEditorOperations.MakeLocal(Owners, Path, typeof(Cost));
            first.ComponentsContainer.TryGet(out Cost local);
            local.Amount = 91;
            Assert.AreEqual(25, Amount(second));
            Assert.AreEqual(25, ((Cost)source.Container.FindLocal(typeof(Cost))).Amount);
            Undo.PerformUndo();
            Assert.AreEqual(25, Amount(first));
            ComponentEditorOperations.Remove(Owners, Path, typeof(Cost));
            Assert.IsFalse(first.ComponentsContainer.Has<Cost>());
            Assert.IsTrue(source.Container.Has<Cost>());
        }

        [Test]
        public void MixedLocalAndSharedSelection_CannotWriteThroughSession()
        {
            first.ComponentsContainer.Add<Cost>().Amount = 9;
            ComponentEditorOperations.FromAsset(new Object[] { second }, Path, typeof(Cost), source, true);
            using (var session = new ComponentMultiEditSession(Owners, Path, typeof(Cost)))
            {
                Assert.IsTrue(session.IsReadOnly);
                session.Property.FindPropertyRelative("_amount").intValue = 99;
                session.Commit();
                Assert.AreEqual(9, Amount(first)); Assert.AreEqual(25, Amount(second));
                Assert.AreEqual(25, ((Cost)source.Container.FindLocal(typeof(Cost))).Amount);
            }
        }

        [UnityTest]
        public IEnumerator SingleAndMultiDrawers_ShowDisabledValuesAndRefreshSourceChanges()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            ComponentEditorOperations.FromAsset(Owners, Path, typeof(Cost), source, true);
            var window = ScriptableObject.CreateInstance<RequirementsDrawerTestWindow>();
            using (var single = new SerializedObject(first))
            using (var multi = new SerializedObject(Owners))
                try
                {
                    var property = single.FindProperty(Path); property.isExpanded = true;
                    var a = new ComponentsDrawer().CreatePropertyGUI(property);
                    property = multi.FindProperty(Path); property.isExpanded = true;
                    var b = new ComponentsDrawer().CreatePropertyGUI(property);
                    window.rootVisualElement.Add(a); window.rootVisualElement.Add(b); window.ShowUtility();
                    yield return WaitFor(() => a.Q<IntegerField>() != null && b.Q<IntegerField>() != null);
                    Assert.IsFalse(a.Q<IntegerField>().enabledInHierarchy);
                    Assert.IsFalse(b.Q<IntegerField>().enabledInHierarchy);
                    Assert.AreEqual(25, a.Q<IntegerField>().value);
                    using (var so = new SerializedObject(source))
                    {
                        ComponentEditorOperations.Find(so.FindProperty(Path), typeof(Cost)).FindPropertyRelative("_amount").intValue = 74;
                        so.ApplyModifiedProperties();
                    }
                    yield return WaitFor(() => a.Q<IntegerField>()?.value == 74 && b.Q<IntegerField>()?.value == 74);
                    Assert.AreEqual(74, Amount(first));
                    var menu = a.Q<UnityEditor.UIElements.ToolbarMenu>("sharedActions");
                    Assert.IsNotNull(menu);
                    Assert.IsNotNull(b.Q<UnityEditor.UIElements.ToolbarMenu>("sharedActions"));
                    menu.menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Make local copy").Execute();
                    yield return WaitFor(() => a.Q<IntegerField>() != null && a.Q<IntegerField>().enabledInHierarchy);
                    first.ComponentsContainer.TryGet(out Cost detached);
                    Assert.AreNotSame(source.Container.FindLocal(typeof(Cost)), detached);
                    Assert.AreEqual(74, detached.Amount);
                }
                finally { window.Close(); }
        }

        [Test]
        public void BrokenReference_RepairCreatesLocalDefaultAndUndoRestoresReference()
        {
            ComponentEditorOperations.FromAsset(Owners, Path, typeof(Cost), source, true);
            source.Container.Remove<Cost>();
            ComponentEditorOperations.Add(Owners, Path, typeof(Cost));
            Assert.AreEqual(0, Amount(first));
            Assert.AreEqual(1, first.ComponentsContainer.Count);
            Undo.PerformUndo();
            Assert.IsFalse(first.ComponentsContainer.Has<Cost>());
            Assert.AreEqual(1, first.ComponentsContainer.Count);
        }

        [Test]
        public void PrefabInstance_ReferenceAndDetachPreservePrefabAndUndo()
        {
            var root = new GameObject("SharedPrefab");
            GameObject instance = null;
            try
            {
                root.AddComponent<WeaponBehaviour>().ComponentsContainer.Add<Cost>().Amount = 4;
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, folder + "/Shared.prefab");
                instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                var target = instance.GetComponent<WeaponBehaviour>();
                ComponentEditorOperations.FromAsset(new Object[] { target }, Path, typeof(Cost), source, true, true);
                target.ComponentsContainer.TryGet(out Cost value);
                Assert.AreEqual(25, value.Amount);
                prefab.GetComponent<WeaponBehaviour>().ComponentsContainer.TryGet(out Cost original);
                Assert.AreEqual(4, original.Amount);
                Assert.IsTrue(PrefabUtility.HasPrefabInstanceAnyOverrides(instance, false));
                ComponentEditorOperations.MakeLocal(new Object[] { target }, Path, typeof(Cost));
                target.ComponentsContainer.TryGet(out Cost local);
                Assert.AreNotSame(value, local);
                Undo.PerformUndo();
                target.ComponentsContainer.TryGet(out Cost restored);
                Assert.AreSame(value, restored);
            }
            finally
            {
                if (instance != null) Object.DestroyImmediate(instance);
                Object.DestroyImmediate(root);
            }
        }

        [UnityTest]
        public IEnumerator Picker_CanChooseAnAssetTypeAndAddSharedReferencesToSelection()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            using (var serialized = new SerializedObject(Owners)) ComponentPickerWindow.Show(serialized, Path);
            var picker = Resources.FindObjectsOfTypeAll<ComponentPickerWindow>().Single();
            try
            {
                yield return WaitFor(() => picker.rootVisualElement.Q<PopupField<string>>() != null);
                picker.rootVisualElement.Q<PopupField<string>>().value = "Shared reference";
                picker.rootVisualElement.Query<UnityEditor.UIElements.ObjectField>().ToList()
                    .Single(field => field.label == "Source asset").value = source;
                var list = picker.rootVisualElement.Q<ListView>();
                Assert.AreEqual(typeof(Cost), list.selectedItem);
                var button = picker.rootVisualElement.Query<Button>().ToList().Single(item => item.text == "Add Reference");
                yield return WaitFor(() => button.worldBound.width > 0);
                Click(button);
                yield return WaitFor(() => first.ComponentsContainer.Has<Cost>() && second.ComponentsContainer.Has<Cost>());
                first.ComponentsContainer.TryGet(out Cost value);
                Assert.AreSame(source.Container.FindLocal(typeof(Cost)), value);
            }
            finally { if (picker != null) picker.Close(); }
        }

        private static void Click(Button button)
        {
            using (var evt = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
            using (var evt = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
        }

        private static int Amount(WeaponAsset asset) { asset.ComponentsContainer.TryGet(out Cost value); return value.Amount; }
        private static IEnumerator WaitFor(Func<bool> condition)
        {
            var deadline = EditorApplication.timeSinceStartup + 4;
            while (!condition() && EditorApplication.timeSinceStartup < deadline) yield return null;
            Assert.IsTrue(condition());
        }
    }
}
