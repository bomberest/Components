using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
    public sealed class LocalRequirementsTests
    {
        private string folder;
        private WeaponAsset owner;
        private ComponentRequirementsProfile byType, local, parent;

        [SetUp]
        public void SetUp()
        {
            folder = "Assets/LocalRequirements_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring(7));
            owner = ScriptableObject.CreateInstance<WeaponAsset>();
            byType = Profile("Type", typeof(Cost));
            using (var serialized = new SerializedObject(byType))
            {
                serialized.FindProperty("_assetScript").objectReferenceValue = MonoScript.FromScriptableObject(owner);
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            parent = Profile("Parent", typeof(Ammo));
            local = Profile("Local", typeof(Power));
            using (var serialized = new SerializedObject(local))
            {
                serialized.FindProperty("_role").enumValueIndex = (int)ComponentRequirementsProfile.ProfileRole.RequirementsOnly;
                serialized.FindProperty("_parent").objectReferenceValue = parent;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        [TearDown]
        public void TearDown()
        {
            if (owner != null) Object.DestroyImmediate(owner);
            AssetDatabase.DeleteAsset(folder);
        }

        private ComponentRequirementsProfile Profile(string name, params Type[] types)
        {
            var profile = ScriptableObject.CreateInstance<ComponentRequirementsProfile>();
            using (var serialized = new SerializedObject(profile))
            {
                var list = serialized.FindProperty("_requiredTypes");
                list.arraySize = types.Length;
                for (var i = 0; i < types.Length; i++) list.GetArrayElementAtIndex(i).stringValue = types[i].AssemblyQualifiedName;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.CreateAsset(profile, folder + "/" + name + ".asset");
            return profile;
        }

        private RequirementsComponent Settings(IComponents container, ComponentRequirementsMode mode) =>
            container.Add(new RequirementsComponent { Mode = mode, ProfileGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(local)) });

        [TestCase(ComponentRequirementsMode.ByType, 1)]
        [TestCase(ComponentRequirementsMode.ByTypeAndProfile, 3)]
        [TestCase(ComponentRequirementsMode.ByProfile, 2)]
        [TestCase(ComponentRequirementsMode.None, 0)]
        public void Modes_ResolveTypeAndLocalInheritance(ComponentRequirementsMode mode, int count)
        {
            Settings(owner.ComponentsContainer, mode);
            var result = ComponentRequirementsValidator.Validate(byType, owner);
            Assert.IsEmpty(result.Errors);
            Assert.AreEqual(count, result.Missing.Count);
            Assert.AreEqual(mode, result.RequirementsMode);
            if (mode == ComponentRequirementsMode.ByTypeAndProfile || mode == ComponentRequirementsMode.ByProfile)
                CollectionAssert.IsSubsetOf(new[] { typeof(Ammo), typeof(Power) }, result.Missing);
        }

        [Test]
        public void AbsentSystemComponent_PreservesTypeDefault_AndRemovingRestoresIt()
        {
            CollectionAssert.AreEqual(new[] { typeof(Cost) }, ComponentRequirementsValidator.Validate(byType, owner).Missing);
            Settings(owner.ComponentsContainer, ComponentRequirementsMode.None);
            Assert.IsEmpty(ComponentRequirementsValidator.Validate(byType, owner).Missing);
            owner.ComponentsContainer.Remove<RequirementsComponent>();
            CollectionAssert.AreEqual(new[] { typeof(Cost) }, ComponentRequirementsValidator.Validate(byType, owner).Missing);
        }

        [Test]
        public void LocalOnly_WorksWithoutTypeProfile_AndSharedComponentsSatisfyRequirements()
        {
            var asset = ScriptableObject.CreateInstance<ComponentsBasicAsset>();
            var shared = ScriptableObject.CreateInstance<ComponentsAsset>();
            try
            {
                Settings(asset.Components, ComponentRequirementsMode.ByProfile);
                shared.Container.Add<Ammo>(); ((ComponentsContainer)asset.Components).AddReference(shared, typeof(Ammo));
                var result = ComponentRequirementsValidator.Validate(asset, "_componentsContainer");
                Assert.IsEmpty(result.Errors);
                CollectionAssert.AreEqual(new[] { typeof(Power) }, result.Missing);
                shared.Container.Remove<Ammo>();
                result = ComponentRequirementsValidator.Validate(asset, "_componentsContainer");
                Assert.AreEqual(2, result.Missing.Count);
                StringAssert.Contains("Broken shared component", string.Join("\n", result.Errors));
            }
            finally { Object.DestroyImmediate(asset); Object.DestroyImmediate(shared); }
        }

        [Test]
        public void MissingOrCyclicLocalProfile_ReportsErrors_OnlyWhenLocalModeIsActive()
        {
            var settings = Settings(owner.ComponentsContainer, ComponentRequirementsMode.ByProfile);
            AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(local));
            StringAssert.Contains("profile is missing", string.Join("\n", ComponentRequirementsValidator.Validate(byType, owner).Errors));
            settings.Mode = ComponentRequirementsMode.None;
            Assert.IsEmpty(ComponentRequirementsValidator.Validate(byType, owner).Errors);
            settings.Mode = ComponentRequirementsMode.ByType;
            Assert.IsEmpty(ComponentRequirementsValidator.Validate(byType, owner).Errors);
            settings.Mode = ComponentRequirementsMode.ByProfile;
            settings.ProfileGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(parent));
            using (var serialized = new SerializedObject(parent))
            { serialized.FindProperty("_parent").objectReferenceValue = parent; serialized.ApplyModifiedPropertiesWithoutUndo(); }
            StringAssert.Contains("cycle", string.Join("\n", ComponentRequirementsValidator.Validate(byType, owner).Errors));
        }

        [Test]
        public void SystemComponents_AreFirstRegardlessOfOrderAndGroup_AndGuidSurvivesAssetRename()
        {
            owner.ComponentsContainer.Add<Cost>();
            var settings = Settings(owner.ComponentsContainer, ComponentRequirementsMode.ByProfile);
            Assert.AreSame(settings, owner.ComponentsContainer.Entries[0]);
            Assert.AreEqual("System", ComponentsContainer.GetGroup(settings));
            Assert.Less(ComponentOrderSettings.instance.CompareWithinGroups(settings, owner.ComponentsContainer.Entries[1]), 0);
            Assert.Less(ComponentOrderSettings.instance.Compare(settings, owner.ComponentsContainer.Entries[1]), 0);
            Assert.IsEmpty(AssetDatabase.RenameAsset(AssetDatabase.GetAssetPath(local), "Renamed local"));
            Assert.AreSame(local, ComponentRequirementsResolution.LocalProfile(settings));
        }

        [Test]
        public void TableSnapshot_TracksRequirementsPerAsset_AndClearsThemAfterModeChange()
        {
            var first = ScriptableObject.CreateInstance<ComponentsBasicAsset>();
            var second = ScriptableObject.CreateInstance<ComponentsBasicAsset>();
            AssetDatabase.CreateAsset(first, folder + "/First.asset");
            AssetDatabase.CreateAsset(second, folder + "/Second.asset");
            var settings = Settings(first.Components, ComponentRequirementsMode.ByProfile);
            Settings(second.Components, ComponentRequirementsMode.None);
            var data = new ComponentTableDataSource();
            var rules = ComponentRequirementsResolution.FromProfiles(Array.Empty<ComponentRequirementsProfile>());
            var required = new HashSet<Type>();
            var snapshot = data.Refresh(typeof(ComponentsBasicAsset), "_componentsContainer", true, true, required,
                (a, b) => string.CompareOrdinal(a.name, b.name), container => ComponentRequirementsResolution.Resolve(container, rules));
            CollectionAssert.AreEquivalent(new[] { typeof(Ammo), typeof(Power) }, data.MissingRequired[first]);
            Assert.IsFalse(data.MissingRequired.ContainsKey(second));
            Assert.IsTrue(snapshot.Samples.ContainsKey(typeof(Ammo)));
            settings.Mode = ComponentRequirementsMode.None;
            required.Clear();
            snapshot = data.Refresh(typeof(ComponentsBasicAsset), "_componentsContainer", false, true, required,
                (a, b) => string.CompareOrdinal(a.name, b.name), container => ComponentRequirementsResolution.Resolve(container, rules));
            Assert.IsFalse(data.MissingRequired.ContainsKey(first));
            Assert.IsEmpty(required);
            Assert.IsTrue(snapshot.Changed.Contains(first));
        }

        [UnityTest]
        public IEnumerator ValidationConfiguration_EditsProfilesAcrossDifferentComponentIndices_WithoutChangingModes()
        {
            var first = ScriptableObject.CreateInstance<ComponentsBasicAsset>();
            var second = ScriptableObject.CreateInstance<ComponentsBasicAsset>();
            AssetDatabase.CreateAsset(first, folder + "/First.asset");
            AssetDatabase.CreateAsset(second, folder + "/Second.asset");
            Settings(first.Components, ComponentRequirementsMode.ByProfile).ProfileGuid = "";
            Settings(second.Components, ComponentRequirementsMode.ByTypeAndProfile).ProfileGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(parent));
            second.Components.Add<Cost>().Amount = 42;
            using (var serialized = new SerializedObject(second))
            {
                ComponentEditorOperations.List(serialized.FindProperty("_componentsContainer")).MoveArrayElement(0, 1);
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            ComponentRequirementsWindow.OpenForOwners(new Object[] { first, second }, "_componentsContainer", true);
            var window = EditorWindow.GetWindow<ComponentRequirementsWindow>();
            try
            {
                var configuration = window.rootVisualElement.Q("validationConfiguration");
                var deadline = EditorApplication.timeSinceStartup + 5;
                while (configuration.Q<ObjectField>("localRequirementsProfile") == null && EditorApplication.timeSinceStartup < deadline) yield return null;
                var picker = configuration.Q<ObjectField>("localRequirementsProfile");
                Assert.IsNotNull(picker);
                Assert.IsTrue(picker.showMixedValue);
                picker.value = local;
                Assert.AreSame(local, ComponentRequirementsResolution.LocalProfile(first.Components.Entries.OfType<RequirementsComponent>().Single()));
                Assert.AreSame(local, ComponentRequirementsResolution.LocalProfile(second.Components.Entries.OfType<RequirementsComponent>().Single()));
                Assert.AreEqual(ComponentRequirementsMode.ByProfile, first.Components.Entries.OfType<RequirementsComponent>().Single().Mode);
                Assert.AreEqual(ComponentRequirementsMode.ByTypeAndProfile, second.Components.Entries.OfType<RequirementsComponent>().Single().Mode);
                Assert.AreEqual(42, second.Components.Entries.OfType<Cost>().Single().Amount);
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Assert.IsNull(ComponentRequirementsResolution.LocalProfile(first.Components.Entries.OfType<RequirementsComponent>().Single()));
                Assert.AreSame(parent, ComponentRequirementsResolution.LocalProfile(second.Components.Entries.OfType<RequirementsComponent>().Single()));
            }
            finally { window.Close(); }
        }

        [Test]
        public void ProfileGuid_EditSessionDetectsHiddenFieldChanges_AndPreservesMixedModes()
        {
            var second = ScriptableObject.CreateInstance<WeaponAsset>();
            try
            {
                Settings(owner.ComponentsContainer, ComponentRequirementsMode.ByProfile).ProfileGuid = "";
                Settings(second.ComponentsContainer, ComponentRequirementsMode.ByTypeAndProfile).ProfileGuid = "";
                using (var session = new ComponentMultiEditSession(new Object[] { owner, second }, "_componentsContainer", typeof(RequirementsComponent)))
                {
                    session.Property.FindPropertyRelative("_profileGuid").stringValue = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(local));
                    session.Commit();
                }
                Assert.AreSame(local, ComponentRequirementsResolution.LocalProfile(owner.ComponentsContainer.Entries.OfType<RequirementsComponent>().Single()));
                Assert.AreSame(local, ComponentRequirementsResolution.LocalProfile(second.ComponentsContainer.Entries.OfType<RequirementsComponent>().Single()));
                Assert.AreEqual(ComponentRequirementsMode.ByTypeAndProfile, second.ComponentsContainer.Entries.OfType<RequirementsComponent>().Single().Mode);
            }
            finally { Object.DestroyImmediate(second); }
        }

        [UnityTest]
        public IEnumerator TableRepair_UsesEachRowsLocalRequirements_AndSupportsUndo()
        {
            var first = ScriptableObject.CreateInstance<ComponentsBasicAsset>();
            var second = ScriptableObject.CreateInstance<ComponentsBasicAsset>();
            var disabled = ScriptableObject.CreateInstance<ComponentsBasicAsset>();
            AssetDatabase.CreateAsset(first, folder + "/First.asset");
            AssetDatabase.CreateAsset(second, folder + "/Second.asset");
            AssetDatabase.CreateAsset(disabled, folder + "/Disabled.asset");
            Settings(first.Components, ComponentRequirementsMode.ByProfile);
            Settings(second.Components, ComponentRequirementsMode.ByProfile).ProfileGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(parent));
            Settings(disabled.Components, ComponentRequirementsMode.None);
            var owners = new Object[] { first, second, disabled };
            ComponentsTableWindow.OpenFor(owners, "_componentsContainer");
            var window = EditorWindow.GetWindow<ComponentsTableWindow>();
            try
            {
                yield return null;
                typeof(ComponentsTableWindow).GetMethod("AddMissingRequiredComponents", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(window, new object[] { owners });
                Assert.IsTrue(first.Components.Has<Power>() && first.Components.Has<Ammo>());
                Assert.IsTrue(second.Components.Has<Ammo>());
                Assert.IsFalse(second.Components.Has<Power>(), "A row must not receive another row's local requirements.");
                Assert.AreEqual(1, disabled.Components.Count);
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Assert.AreEqual(1, first.Components.Count);
                Assert.AreEqual(1, second.Components.Count);
                Assert.AreEqual(1, disabled.Components.Count);
            }
            finally { window.Close(); }
        }

        [UnityTest]
        public IEnumerator ProfilePicker_CommitsThroughMultiEditBuffer_AndSupportsUndo()
        {
            Settings(owner.ComponentsContainer, ComponentRequirementsMode.ByProfile).ProfileGuid = "";
            using (var session = new ComponentMultiEditSession(new Object[] { owner }, "_componentsContainer", typeof(RequirementsComponent)))
            {
                session.Property.isExpanded = true;
                var window = ScriptableObject.CreateInstance<RequirementsDrawerTestWindow>();
                try
                {
                    var gui = new RequirementsComponentDrawer().CreatePropertyGUI(session.Property);
                    gui.RegisterCallback<SerializedPropertyChangeEvent>(evt => session.Commit(evt.changedProperty.propertyPath));
                    window.rootVisualElement.Add(gui); gui.Bind(session.Serialized); window.ShowUtility();
                    yield return null; yield return null;
                    gui.Q<ObjectField>("localRequirementsProfile").value = local;
                    Assert.AreSame(local, ComponentRequirementsResolution.LocalProfile((RequirementsComponent)owner.ComponentsContainer.Entries[0]));
                    Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                    Assert.IsNull(ComponentRequirementsResolution.LocalProfile((RequirementsComponent)owner.ComponentsContainer.Entries[0]));
                    Undo.PerformRedo();
                    Assert.AreSame(local, ComponentRequirementsResolution.LocalProfile((RequirementsComponent)owner.ComponentsContainer.Entries[0]));
                }
                finally { window.Close(); }
            }
        }
    }
}
