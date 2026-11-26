using System.Collections;
using System.Linq;
using Anvelop.Components.Editor;
using Anvelop.Components.Samples;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Anvelop.Components.Tests
{
    public sealed class BehaviourRequirementsTests
    {
        private Scene _scene;
        private GameObject _root;
        private GameObject _instance;
        private WeaponBehaviour _weapon;
        private ComponentRequirementsProfile _profile;
        private string _prefabPath;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("BehaviourRequirementsTest");
            _scene = _root.scene;
            _weapon = _root.AddComponent<WeaponBehaviour>();
            _profile = ScriptableObject.CreateInstance<ComponentRequirementsProfile>();
            using (var serialized = new SerializedObject(_profile))
            {
                serialized.FindProperty("_assetScript").objectReferenceValue = ComponentRequirementsNavigation.GetOwnerScript(_weapon);
                serialized.FindProperty("_containerPath").stringValue = "oldName";
                var types = serialized.FindProperty("_requiredTypes");
                types.arraySize = 1;
                types.GetArrayElementAtIndex(0).stringValue = typeof(Cost).AssemblyQualifiedName;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        [TearDown]
        public void TearDown()
        {
            if (_instance != null) Object.DestroyImmediate(_instance);
            if (_root != null) Object.DestroyImmediate(_root);
            if (_profile != null) Object.DestroyImmediate(_profile);
            if (!string.IsNullOrEmpty(_prefabPath)) AssetDatabase.DeleteAsset(_prefabPath);
            _prefabPath = null;
        }

        [Test]
        public void Validate_BehaviourSupportsAutoPathAndMissingRequirements()
        {
            Assert.AreEqual(typeof(WeaponBehaviour), _profile.AssetType);
            Assert.AreEqual("_componentsContainer", _profile.ContainerPath);
            var result = ComponentRequirementsValidator.Validate(_profile, _weapon);
            Assert.IsEmpty(result.Errors);
            CollectionAssert.AreEqual(new[] { typeof(Cost) }, result.Missing);
            _weapon.ComponentsContainer.Add<Cost>();
            Assert.IsTrue(ComponentRequirementsValidator.Validate(_profile, _weapon).IsValid);
        }

        [Test]
        public void Drawer_BehaviourOffersRequirementNavigation()
        {
            using (var serialized = new SerializedObject(_weapon))
            {
                var ui = new ComponentsDrawer().CreatePropertyGUI(serialized.FindProperty("_componentsContainer"));
                Assert.IsTrue(ui.Query<Button>().ToList().Any(button => button.text == "Requirement"));
            }
        }

        [Test]
        public void Scan_IncludesInactiveSceneObjectsAndPrefabChildrenWithoutMutatingThem()
        {
            var child = new GameObject("Child");
            child.transform.SetParent(_root.transform);
            var childWeapon = child.AddComponent<WeaponBehaviour>();
            child.SetActive(false);
            _prefabPath = AssetDatabase.GenerateUniqueAssetPath("Assets/RequirementsBehaviourTest.prefab");
            var prefab = PrefabUtility.SaveAsPrefabAsset(_root, _prefabPath);
            var before = EditorJsonUtility.ToJson(childWeapon);
            var results = ComponentRequirementsValidator.Scan(_profile);
            Assert.AreEqual(1, results.Count(result => result.Asset == _weapon));
            Assert.AreEqual(1, results.Count(result => result.Asset == childWeapon));
            foreach (var behaviour in prefab.GetComponentsInChildren<WeaponBehaviour>(true))
                Assert.AreEqual(1, results.Count(result => result.Asset == behaviour));
            Assert.AreEqual(before, EditorJsonUtility.ToJson(childWeapon));
            StringAssert.Contains("Child", ComponentRequirementsValidator.GetLocation(childWeapon));
            StringAssert.Contains(string.IsNullOrEmpty(_scene.path) ? "unsaved scene" : _scene.path,
                ComponentRequirementsValidator.GetLocation(childWeapon));
            StringAssert.Contains(_prefabPath, ComponentRequirementsValidator.GetLocation(prefab.GetComponent<WeaponBehaviour>()));
        }

        [UnityTest]
        public IEnumerator Window_RepairsPrefabInstanceWithUndoWithoutChangingPrefab()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Window interaction requires a graphics device.");
            _prefabPath = AssetDatabase.GenerateUniqueAssetPath("Assets/RequirementsBehaviourTest.prefab");
            var prefab = PrefabUtility.SaveAsPrefabAsset(_root, _prefabPath);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, _scene);
            _instance = instance;
            instance.name = "RequirementsInstanceOnly";
            var behaviour = instance.GetComponent<WeaponBehaviour>();
            ComponentRequirementsWindow window = null;
            try
            {
                ComponentRequirementsWindow.Open(_profile);
                window = EditorWindow.GetWindow<ComponentRequirementsWindow>();
                window.rootVisualElement.Q<ToolbarSearchField>().value = instance.name;
                window.rootVisualElement.Q<ListView>("validationList").SetSelection(0);
                yield return null;
                yield return null;
                var add = window.rootVisualElement.Query<Button>().ToList().First(button => button.text == "Add");
                Assert.IsTrue(add.enabledInHierarchy);
                using (var evt = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = add.worldBound.center }))
                    add.SendEvent(evt);
                using (var evt = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = add.worldBound.center }))
                    add.SendEvent(evt);
                yield return null;
                Assert.IsTrue(behaviour.ComponentsContainer.Has<Cost>());
                Assert.IsFalse(prefab.GetComponent<WeaponBehaviour>().ComponentsContainer.Has<Cost>());
                Assert.IsTrue(PrefabUtility.GetPropertyModifications(instance).Any(modification => modification.propertyPath.Contains("_componentsContainer")));
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.IsFalse(behaviour.ComponentsContainer.Has<Cost>());
                Undo.PerformRedo();
                Assert.IsTrue(behaviour.ComponentsContainer.Has<Cost>());
            }
            finally
            {
                if (window != null) window.Close();
            }
        }
    }
}
