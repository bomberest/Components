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

namespace Anvelop.Components.Tests
{
    public sealed class ComponentRequirementsTests
    {
        private class SingleContainer
        {
            [SerializeField] private Components _renamed = new Components();
            public Components Value => _renamed;
        }

        private class InheritedContainer : SingleContainer { }

        private class MultipleContainers : SingleContainer
        {
            public Components Other;
            public Components NotSerialized { get; set; }
        }

        [System.Serializable]
        private class NestedData { public Components Items; }
        private class NestedContainer { public NestedData Data; }

        private ComponentRequirementsProfile _profile;
        private WeaponAsset _weapon;
        private string _windowTestAssetPath;

        [SetUp]
        public void SetUp()
        {
            _weapon = ScriptableObject.CreateInstance<WeaponAsset>();
            _profile = ScriptableObject.CreateInstance<ComponentRequirementsProfile>();
            using (var serialized = new SerializedObject(_profile))
            {
                serialized.FindProperty("_assetScript").objectReferenceValue = MonoScript.FromScriptableObject(_weapon);
                var types = serialized.FindProperty("_requiredTypes");
                types.arraySize = 2;
                types.GetArrayElementAtIndex(0).stringValue = typeof(Cost).AssemblyQualifiedName;
                types.GetArrayElementAtIndex(1).stringValue = typeof(TitleLocalization).AssemblyQualifiedName;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_windowTestAssetPath)) AssetDatabase.DeleteAsset(_windowTestAssetPath);
            _windowTestAssetPath = null;
            if (_weapon != null) UnityEngine.Object.DestroyImmediate(_weapon);
            UnityEngine.Object.DestroyImmediate(_profile);
        }

        [Test]
        public void Validate_ReportsOnlyMissingRequirements_AndAllowsExtraComponents()
        {
            _weapon.Components.Add<Cost>();
            _weapon.Components.Add<View>();
            var result = ComponentRequirementsValidator.Validate(_profile, _weapon);
            CollectionAssert.AreEqual(new[] { typeof(TitleLocalization) }, result.Missing);
            Assert.IsEmpty(result.Errors);
            Assert.IsFalse(result.IsValid);
            _weapon.Components.Add<TitleLocalization>();
            Assert.IsTrue(ComponentRequirementsValidator.Validate(_profile, _weapon).IsValid);
        }

        [Test]
        public void Validate_DoesNotMutateAsset()
        {
            var before = EditorJsonUtility.ToJson(_weapon);
            ComponentRequirementsValidator.Validate(_profile, _weapon);
            Assert.AreEqual(before, EditorJsonUtility.ToJson(_weapon));
        }

        [TestCase("missing")]
        [TestCase("")]
        [TestCase("_components._components")]
        [TestCase("m_Name")]
        public void Validate_MissingOrStalePathFindsTheComponentsField(string path)
        {
            using (var serialized = new SerializedObject(_profile))
            {
                serialized.FindProperty("_containerPath").stringValue = path;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            var result = ComponentRequirementsValidator.Validate(_profile, _weapon);
            Assert.AreEqual("_components", _profile.ContainerPath);
            Assert.IsEmpty(result.Errors);
            Assert.AreEqual(2, result.Missing.Count);
        }

        [Test]
        public void ContainerPaths_ResolveInheritedAndNestedSerializedFields()
        {
            Assert.AreEqual("_renamed", ComponentContainerPaths.Resolve(typeof(InheritedContainer), "oldName"));
            Assert.AreEqual("Data.Items", ComponentContainerPaths.Resolve(typeof(NestedContainer), null));
        }

        [Test]
        public void ContainerPaths_RequireAChoiceWhenSeveralFieldsMatch()
        {
            CollectionAssert.AreEquivalent(new[] { "_renamed", "Other" }, ComponentContainerPaths.Find(typeof(MultipleContainers)));
            Assert.IsNull(ComponentContainerPaths.Resolve(typeof(MultipleContainers), "oldName"));
            Assert.AreEqual("Other", ComponentContainerPaths.Resolve(typeof(MultipleContainers), "Other"));
            Assert.IsNull(ComponentContainerPaths.Resolve(typeof(Cost), "_components"));
        }

        [Test]
        public void RequirementNavigation_FindsProfileAfterContainerRename()
        {
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/RequirementsNavigationTest.asset");
            var previousSelection = Selection.activeObject;
            try
            {
                using (var serialized = new SerializedObject(_profile))
                {
                    serialized.FindProperty("_containerPath").stringValue = "oldName";
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                AssetDatabase.CreateAsset(_profile, path);
                CollectionAssert.Contains(ComponentRequirementsNavigation.FindProfiles(typeof(WeaponAsset), "_components"), _profile);
                Assert.IsEmpty(ComponentRequirementsNavigation.FindProfiles(typeof(WeaponAsset), "otherContainer"));
            }
            finally
            {
                Selection.activeObject = previousSelection;
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void Validate_LostRequiredTypeIsAnError()
        {
            using (var serialized = new SerializedObject(_profile))
            {
                serialized.FindProperty("_requiredTypes").GetArrayElementAtIndex(0).stringValue = "Lost.Type, Lost.Assembly";
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            var result = ComponentRequirementsValidator.Validate(_profile, _weapon);
            Assert.IsFalse(result.IsValid);
            StringAssert.Contains("missing or unsupported", result.Errors[0]);
        }

        [Test]
        public void Validate_NullAndDuplicateEntriesAreErrors()
        {
            using (var serialized = new SerializedObject(_weapon))
            {
                var list = serialized.FindProperty("_components._components");
                list.arraySize = 3;
                list.GetArrayElementAtIndex(0).managedReferenceValue = new Cost();
                list.GetArrayElementAtIndex(1).managedReferenceValue = new Cost();
                list.GetArrayElementAtIndex(2).managedReferenceValue = null;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            var result = ComponentRequirementsValidator.Validate(_profile, _weapon);
            Assert.AreEqual(2, result.Errors.Count);
            Assert.IsFalse(result.IsValid);
        }

        [Test]
        public void Validate_DuplicateRequirementsAreReportedOnce()
        {
            using (var serialized = new SerializedObject(_profile))
            {
                var types = serialized.FindProperty("_requiredTypes");
                types.GetArrayElementAtIndex(1).stringValue = typeof(Cost).AssemblyQualifiedName;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            CollectionAssert.AreEqual(new[] { typeof(Cost) }, ComponentRequirementsValidator.Validate(_profile, _weapon).Missing);
        }

        [Test]
        public void Scan_FindsMainAssetsAndSubAssets()
        {
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/RequirementsScanTest.asset");
            var main = ScriptableObject.CreateInstance<WeaponAsset>();
            var child = ScriptableObject.CreateInstance<WeaponAsset>();
            try
            {
                AssetDatabase.CreateAsset(main, path);
                AssetDatabase.AddObjectToAsset(child, main);
                AssetDatabase.SaveAssets();
                var results = ComponentRequirementsValidator.Scan(_profile);
                Assert.AreEqual(1, results.FindAll(result => result.Asset == main).Count);
                Assert.AreEqual(1, results.FindAll(result => result.Asset == child).Count);
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
            }
        }

        [UnityTest]
        public IEnumerator Window_AddRequirementSupportsUndoAndRedo()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Window interaction requires a graphics device; run Unity without -nographics.");
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/RequirementsWindowTest.asset");
            _windowTestAssetPath = path;
            ComponentRequirementsWindow window = null;
            try
            {
                _weapon.name = "Requirements window test";
                AssetDatabase.CreateAsset(_weapon, path);
                ComponentRequirementsWindow.Open(_profile);
                window = UnityEditor.EditorWindow.GetWindow<ComponentRequirementsWindow>();
                window.rootVisualElement.Q<ToolbarSearchField>().value = path;
                window.rootVisualElement.Q<ListView>("validationList").SetSelection(0);
                yield return null;
                yield return null;
                Assert.IsTrue(window.rootVisualElement.Query<Button>().ToList().Any(button => button.text == "Add"
                    && button.parent.Query<Label>().ToList().Any(label => label.text == "Cost")
                    && button.parent.Query<Label>().ToList().Any(label => label.text == "Missing")));
                var add = window.rootVisualElement.Query<Button>().ToList().First(button => button.text == "Add");
                Assert.IsTrue(add.enabledInHierarchy, "The Add button must be enabled for an editable asset and a runtime component.");
                using (var evt = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = add.worldBound.center }))
                    add.SendEvent(evt);
                using (var evt = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = add.worldBound.center }))
                    add.SendEvent(evt);
                yield return null;
                Assert.IsTrue(_weapon.Components.Has<Cost>());
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.IsFalse(_weapon.Components.Has<Cost>());
                Undo.PerformRedo();
                Assert.IsTrue(_weapon.Components.Has<Cost>());
            }
            finally
            {
                if (window != null) window.Close();
                AssetDatabase.DeleteAsset(path);
            }
        }

        [UnityTest]
        public IEnumerator ProfileInspector_UsesTypeSelectorAndSharedRequirementPicker()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Window interaction requires a graphics device.");
            ComponentRequirementsWindow window = null;
            EditorWindow picker = null;
            try
            {
                ComponentRequirementsWindow.Open(_profile);
                window = EditorWindow.GetWindow<ComponentRequirementsWindow>();
                window.rootVisualElement.Q<ToolbarMenu>("validationMenu:View").menu.MenuItems()
                    .OfType<DropdownMenuAction>().Single(item => item.name == "Profile settings").Execute();
                yield return null;
                yield return null;
                var scriptPicker = window.rootVisualElement.Q<PopupField<MonoScript>>("assetScriptPicker");
                Assert.IsNotNull(scriptPicker);
                Assert.AreEqual("Type", scriptPicker.label);
                Assert.IsNull(window.rootVisualElement.Q<ObjectField>("assetScriptPicker"));
                Assert.AreEqual(MonoScript.FromScriptableObject(_weapon), scriptPicker.value);
                Assert.IsTrue(scriptPicker.choices.Any(script => script != null && script.GetClass() == typeof(WeaponBehaviour)));
                Assert.IsFalse(scriptPicker.choices.Any(script => script != null && script.GetClass() == typeof(ComponentRequirementsProfile)));
                Assert.AreEqual("_components", window.rootVisualElement.Q<PopupField<string>>("containerPicker").value);
                Click(window.rootVisualElement.Q("validationConfiguration").Query<Button>().ToList().First(button => button.text == "+ Add"));
                yield return null;
                picker = Resources.FindObjectsOfTypeAll<EditorWindow>().First(item => item.titleContent.text == "Add Requirement");
                var search = picker.rootVisualElement.Q<ToolbarSearchField>();
                search.value = "Cost";
                picker.rootVisualElement.Q<ListView>().selectedIndex = 0;
                Assert.IsFalse(picker.rootVisualElement.Query<Button>().ToList().First(button => button.text == "Add Requirement").enabledSelf);
                search.value = typeof(View).FullName;
                yield return null;
                Assert.AreEqual(typeof(View), picker.rootVisualElement.Q<ListView>().selectedItem);
                Click(picker.rootVisualElement.Query<Button>().ToList().First(button => button.text == "Add Requirement"));
                yield return null;
                CollectionAssert.Contains(_profile.RequiredTypes, typeof(View).AssemblyQualifiedName);
                Assert.AreEqual(0, _weapon.Components.Count);
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                CollectionAssert.DoesNotContain(_profile.RequiredTypes, typeof(View).AssemblyQualifiedName);
                Undo.PerformRedo();
                CollectionAssert.Contains(_profile.RequiredTypes, typeof(View).AssemblyQualifiedName);
            }
            finally
            {
                if (picker != null) picker.Close();
                if (window != null) window.Close();
            }
        }

        [UnityTest]
        public IEnumerator ProfileTypeSelector_ChangesTargetWithUndoAndAllowsSharedRequirementsWithoutTarget()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics.");
            var editor = UnityEditor.Editor.CreateEditor(_profile);
            var host = ScriptableObject.CreateInstance<RequirementsDrawerTestWindow>();
            try
            {
                host.rootVisualElement.Add(editor.CreateInspectorGUI());
                host.ShowUtility();
                var picker = host.rootVisualElement.Q<PopupField<MonoScript>>("assetScriptPicker");
                yield return null;
                var originalRequirements = _profile.RequiredTypes.ToArray();
                var weaponScript = MonoScript.FromScriptableObject(_weapon);
                var behaviourScript = picker.choices.Single(script => script != null && script.GetClass() == typeof(WeaponBehaviour));
                Assert.IsTrue(picker.choices.Where(script => script != null).All(script =>
                    ComponentRequirementsValidator.IsSupportedOwner(script.GetClass()) && !script.GetClass().IsAbstract
                    && !script.GetClass().ContainsGenericParameters && ComponentContainerPaths.Find(script.GetClass()).Count > 0));
                picker.value = behaviourScript;
                Assert.AreEqual(typeof(WeaponBehaviour), _profile.AssetType);
                Assert.AreEqual("_components", _profile.ContainerPath);
                CollectionAssert.AreEqual(originalRequirements, _profile.RequiredTypes);
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                yield return new WaitForSecondsRealtime(0.4f);
                Assert.AreSame(weaponScript, picker.value);
                Assert.AreEqual(typeof(WeaponAsset), _profile.AssetType);
                Undo.PerformRedo();
                yield return new WaitForSecondsRealtime(0.4f);
                Assert.AreSame(behaviourScript, picker.value);
                picker.value = null;
                Assert.IsNull(_profile.AssetType);
                CollectionAssert.AreEqual(originalRequirements, _profile.RequiredTypes);
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                yield return new WaitForSecondsRealtime(0.4f);
                Assert.AreSame(behaviourScript, picker.value);
                Assert.AreEqual(typeof(WeaponBehaviour), _profile.AssetType);
            }
            finally
            {
                host.Close();
                if (editor != null) Object.DestroyImmediate(editor);
            }
        }

        private static void Click(Button button)
        {
            using (var evt = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = button.worldBound.center }))
                button.SendEvent(evt);
            using (var evt = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = button.worldBound.center }))
                button.SendEvent(evt);
        }
    }
}
