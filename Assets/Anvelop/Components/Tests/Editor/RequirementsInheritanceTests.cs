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

namespace Anvelop.Components.Tests
{
    public sealed class RequirementsInheritanceTests
    {
        private ComponentRequirementsProfile _parent;
        private ComponentRequirementsProfile _child;
        private ComponentRequirementsProfile _grandparent;
        private WeaponAsset _weapon;

        [SetUp]
        public void SetUp()
        {
            _parent = ScriptableObject.CreateInstance<ComponentRequirementsProfile>();
            _parent.name = "Common requirements";
            _child = ScriptableObject.CreateInstance<ComponentRequirementsProfile>();
            _child.name = "Specialized requirements";
            _grandparent = ScriptableObject.CreateInstance<ComponentRequirementsProfile>();
            _weapon = ScriptableObject.CreateInstance<WeaponAsset>();
            using (var serialized = new SerializedObject(_child))
            {
                serialized.FindProperty("_assetScript").objectReferenceValue = MonoScript.FromScriptableObject(_weapon);
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            SetParent(_child, _parent);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_child);
            UnityEngine.Object.DestroyImmediate(_parent);
            UnityEngine.Object.DestroyImmediate(_grandparent);
            UnityEngine.Object.DestroyImmediate(_weapon);
        }

        [Test]
        public void RequirementsOnlyProfile_ProvidesInheritedRequirementsWithoutTargetButNeverValidatesObjects()
        {
            Assert.IsTrue(_child.IsValidationProfile, "Existing profiles keep their validation behavior by default.");
            using (var serialized = new SerializedObject(_parent))
            {
                serialized.FindProperty("_role").enumValueIndex = (int)ComponentRequirementsProfile.ProfileRole.RequirementsOnly;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            SetTypes(_parent, typeof(Cost));
            SetTypes(_child, typeof(View));
            Assert.IsEmpty(ComponentRequirementsValidator.ValidateProfile(_parent));
            Assert.IsEmpty(ComponentRequirementsValidator.Scan(_parent));
            var direct = ComponentRequirementsValidator.Validate(_parent, _weapon);
            Assert.IsFalse(direct.IsValid);
            Assert.IsTrue(direct.Errors.Any(error => error.Contains("only provides inherited requirements")));
            var inherited = ComponentRequirementsValidator.Validate(_child, _weapon);
            CollectionAssert.AreEquivalent(new[] { typeof(Cost), typeof(View) }, inherited.Missing);
            _weapon.Components.Add<Cost>();
            CollectionAssert.AreEqual(new[] { typeof(View) }, ComponentRequirementsValidator.Validate(_child, _weapon).Missing);
            SetTypes(_parent, typeof(Speed));
            CollectionAssert.AreEquivalent(new[] { typeof(Speed), typeof(View) }, ComponentRequirementsValidator.Validate(_child, _weapon).Missing);
        }

        private static void SetParent(ComponentRequirementsProfile child, ComponentRequirementsProfile parent)
        {
            using (var serialized = new SerializedObject(child))
            {
                serialized.FindProperty("_parent").objectReferenceValue = parent;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetTypes(ComponentRequirementsProfile profile, params Type[] types)
        {
            using (var serialized = new SerializedObject(profile))
            {
                var list = serialized.FindProperty("_requiredTypes");
                list.arraySize = types.Length;
                for (var i = 0; i < types.Length; i++) list.GetArrayElementAtIndex(i).stringValue = types[i].AssemblyQualifiedName;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        [Test]
        public void Resolve_MergesAncestorsOnceAndRetainsTheDefiningProfile()
        {
            SetParent(_parent, _grandparent);
            SetTypes(_grandparent, typeof(Cost));
            SetTypes(_parent, typeof(Cost), typeof(TitleLocalization));
            SetTypes(_child, typeof(View), typeof(Cost));
            var resolved = _child.GetRequirements(out var error);
            Assert.IsNull(error);
            CollectionAssert.AreEqual(new[] { typeof(Cost), typeof(TitleLocalization), typeof(View) },
                resolved.Select(item => ComponentRequirementsProfile.ResolveType(item.TypeName)));
            Assert.AreSame(_grandparent, resolved[0].Source);
            Assert.AreSame(_parent, resolved[1].Source);
            Assert.AreSame(_child, resolved[2].Source);
            Assert.AreEqual(2, _child.RequiredTypes.Count, "Inherited requirements must not be copied into local storage.");
            var result = ComponentRequirementsValidator.Validate(_child, _weapon);
            Assert.IsEmpty(result.Errors, "A parent used only for common requirements needs no target script.");
            Assert.AreEqual(3, result.Missing.Count);
            _weapon.Components.Add<Cost>();
            _weapon.Components.Add<TitleLocalization>();
            _weapon.Components.Add<View>();
            Assert.IsTrue(ComponentRequirementsValidator.Validate(_child, _weapon).IsValid);
        }

        [Test]
        public void Resolve_ChangesAndDetachingParentDoNotMutateChildRequirements()
        {
            SetTypes(_parent, typeof(Cost));
            SetTypes(_child, typeof(View));
            var before = EditorJsonUtility.ToJson(_child);
            SetTypes(_parent, typeof(TitleLocalization));
            CollectionAssert.AreEqual(new[] { typeof(TitleLocalization), typeof(View) },
                ComponentRequirementsValidator.Validate(_child, _weapon).Missing);
            Assert.AreEqual(before, EditorJsonUtility.ToJson(_child));
            SetParent(_child, null);
            CollectionAssert.AreEqual(new[] { typeof(View) }, ComponentRequirementsValidator.Validate(_child, _weapon).Missing);
        }

        [Test]
        public void Cycles_AreRejectedAndMalformedSerializedCyclesFailValidation()
        {
            Assert.IsFalse(_child.CanSetParent(_child));
            Assert.IsFalse(_parent.CanSetParent(_child));
            Assert.IsTrue(_child.CanSetParent(null));
            SetParent(_parent, _child);
            _child.GetRequirements(out var error);
            StringAssert.Contains("cycle", error);
            Assert.IsFalse(ComponentRequirementsValidator.Validate(_child, _weapon).IsValid);
            Assert.IsTrue(ComponentRequirementsValidator.ValidateProfile(_child).Any(message => message.Contains("cycle")));
        }

        [Test]
        public void MissingInheritedTypeReportsItsSource()
        {
            using (var serialized = new SerializedObject(_parent))
            {
                var types = serialized.FindProperty("_requiredTypes");
                types.arraySize = 1;
                types.GetArrayElementAtIndex(0).stringValue = "Missing.Type, Missing.Assembly";
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            var errors = ComponentRequirementsValidator.ValidateProfile(_child);
            Assert.AreEqual(1, errors.Count);
            StringAssert.Contains(_parent.name, errors[0]);
        }

        [UnityTest]
        public IEnumerator Inspector_ChangesParentWithUndoAndRejectsCycles()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics.");
            SetTypes(_parent, typeof(Cost));
            ComponentRequirementsWindow window = null;
            EditorWindow componentPicker = null;
            try
            {
                ComponentRequirementsWindow.Open(_child);
                window = EditorWindow.GetWindow<ComponentRequirementsWindow>();
                yield return null;
                yield return null;
                var requirementsTab = window.rootVisualElement.Q<Button>("validationRequirementsTab");
                using (var evt = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = requirementsTab.worldBound.center }))
                    requirementsTab.SendEvent(evt);
                using (var evt = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = requirementsTab.worldBound.center }))
                    requirementsTab.SendEvent(evt);
                yield return null;
                var picker = window.rootVisualElement.Q<ObjectField>("parentProfilePicker");
                Assert.AreSame(_parent, picker.value);
                Assert.IsTrue(window.rootVisualElement.Query<Button>().ToList().Any(button => button.text == "From " + _parent.name));
                var add = window.rootVisualElement.Q("validationConfiguration").Query<Button>().ToList().First(button => button.text == "+ Add");
                using (var evt = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = add.worldBound.center }))
                    add.SendEvent(evt);
                using (var evt = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = add.worldBound.center }))
                    add.SendEvent(evt);
                yield return null;
                componentPicker = Resources.FindObjectsOfTypeAll<EditorWindow>().First(item => item.titleContent.text == "Add Requirement");
                componentPicker.rootVisualElement.Q<ToolbarSearchField>().value = "Cost";
                componentPicker.rootVisualElement.Q<ListView>().selectedIndex = 0;
                Assert.IsFalse(componentPicker.rootVisualElement.Query<Button>().ToList().First(button => button.text == "Add Requirement").enabledSelf);
                componentPicker.Close();
                SetTypes(_parent, typeof(TitleLocalization));
                yield return new WaitForSecondsRealtime(0.5f);
                Assert.IsTrue(window.rootVisualElement.Query<Label>().ToList().Any(label => label.text == "Title Localization"));
                picker.value = _child;
                Assert.AreSame(_parent, _child.Parent);
                Assert.AreSame(_parent, picker.value);
                picker.value = null;
                Assert.IsNull(_child.Parent);
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.AreSame(_parent, _child.Parent);
                Undo.PerformRedo();
                Assert.IsNull(_child.Parent);
            }
            finally
            {
                if (componentPicker != null) componentPicker.Close();
                if (window != null) window.Close();
            }
        }
    }
}
