using System.Collections;
using System.Linq;
using Anvelop.Components.Editor;
using Anvelop.Components.Samples;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Anvelop.Components.Tests
{
    public sealed class RequirementsDrawerTestWindow : EditorWindow { }

    public sealed class ComponentsDrawerRequirementsTests
    {
        [UnityTest]
        public IEnumerator Drawer_RefreshesMissingRequirementsAfterRepairParentChangesAndUndo()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Window interaction requires a graphics device.");
            var weapon = ScriptableObject.CreateInstance<WeaponAsset>();
            weapon.ComponentsContainer.Add<TempTitleLocalization>();
            var parent = ScriptableObject.CreateInstance<ComponentRequirementsProfile>();
            var profile = ScriptableObject.CreateInstance<ComponentRequirementsProfile>();
            var parentPath = AssetDatabase.GenerateUniqueAssetPath("Assets/DrawerParentTest.asset");
            var profilePath = AssetDatabase.GenerateUniqueAssetPath("Assets/DrawerProfileTest.asset");
            RequirementsDrawerTestWindow window = null;
            SerializedObject serializedWeapon = null;
            try
            {
                SetRequired(parent, typeof(Cost));
                AssetDatabase.CreateAsset(parent, parentPath);
                using (var serialized = new SerializedObject(profile))
                {
                    serialized.FindProperty("_assetScript").objectReferenceValue = MonoScript.FromScriptableObject(weapon);
                    serialized.FindProperty("_parent").objectReferenceValue = parent;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                AssetDatabase.CreateAsset(profile, profilePath);
                window = ScriptableObject.CreateInstance<RequirementsDrawerTestWindow>();
                serializedWeapon = new SerializedObject(weapon);
                var property = serializedWeapon.FindProperty("_componentsContainer");
                property.isExpanded = false;
                var drawer = new ComponentsDrawer().CreatePropertyGUI(property);
                window.rootVisualElement.Add(drawer);
                window.ShowUtility();
                yield return null;
                yield return null;
                var warning = drawer.Q<HelpBox>("requirementsWarning");
                var foldout = drawer.Q<Foldout>(className: "acmp-container");
                Assert.IsTrue(warning.ClassListContains("acmp-hidden"));
                var missingGroup = drawer.Q("missingRequirements");
                Assert.IsNotNull(missingGroup);
                Assert.AreEqual(0, missingGroup.parent.IndexOf(missingGroup), "Missing rows must precede existing components.");
                Assert.AreEqual(typeof(Cost), missingGroup.Children().Single().userData);
                StringAssert.Contains("Missing 1", foldout.text);

                foldout.value = true;
                var filter = drawer.Q<PopupField<string>>();
                filter.value = "Ready";
                Assert.IsTrue(missingGroup.ClassListContains("acmp-hidden"));
                filter.value = "Missing";
                Assert.IsFalse(missingGroup.ClassListContains("acmp-hidden"));
                filter.value = "All";
                yield return null;
                Undo.IncrementCurrentGroup();
                var add = missingGroup.Q<Button>();
                Assert.AreEqual("Add", add.text);
                Assert.IsTrue(add.enabledInHierarchy);
                Click(add);
                Click(add);
                Undo.FlushUndoRecordObjects();
                yield return null;
                yield return null;
                Assert.IsTrue(weapon.ComponentsContainer.Has<Cost>());
                Assert.AreEqual(2, weapon.ComponentsContainer.Count, "Repeated clicks must not add duplicate components.");
                var repairDeadline = EditorApplication.timeSinceStartup + 2;
                while (drawer.Q("missingRequirements") != null && EditorApplication.timeSinceStartup < repairDeadline) yield return null;
                Assert.IsNull(drawer.Q("missingRequirements"));
                Assert.IsTrue(warning.ClassListContains("acmp-hidden"));
                Undo.PerformUndo();
                var undoDeadline = EditorApplication.timeSinceStartup + 2;
                while (drawer.Q("missingRequirements") == null && EditorApplication.timeSinceStartup < undoDeadline) yield return null;
                Assert.AreEqual(typeof(Cost), drawer.Q("missingRequirements").Children().Single().userData);

                SetRequired(parent, typeof(View));
                var deadline = EditorApplication.timeSinceStartup + 2;
                while (drawer.Q("missingRequirements")?.Children().Single().userData as System.Type != typeof(View)
                    && EditorApplication.timeSinceStartup < deadline) yield return null;
                Assert.AreEqual(typeof(View), drawer.Q("missingRequirements").Children().Single().userData);
                using (var serialized = new SerializedObject(parent))
                {
                    serialized.FindProperty("_parent").objectReferenceValue = profile;
                    serialized.ApplyModifiedProperties();
                }
                var errorDeadline = EditorApplication.timeSinceStartup + 2;
                while (warning.messageType != HelpBoxMessageType.Error && EditorApplication.timeSinceStartup < errorDeadline) yield return null;
                Assert.AreEqual(HelpBoxMessageType.Error, warning.messageType);
                StringAssert.Contains("cycle", warning.text);
                StringAssert.Contains("Requirements error", foldout.text);
            }
            finally
            {
                if (window != null) window.Close();
                serializedWeapon?.Dispose();
                AssetDatabase.DeleteAsset(profilePath);
                AssetDatabase.DeleteAsset(parentPath);
                if (profile != null) Object.DestroyImmediate(profile);
                if (parent != null) Object.DestroyImmediate(parent);
                Object.DestroyImmediate(weapon);
            }
        }

        private static void SetRequired(ComponentRequirementsProfile profile, System.Type type)
        {
            using (var serialized = new SerializedObject(profile))
            {
                var list = serialized.FindProperty("_requiredTypes");
                list.arraySize = 1;
                list.GetArrayElementAtIndex(0).stringValue = type.AssemblyQualifiedName;
                serialized.ApplyModifiedProperties();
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
