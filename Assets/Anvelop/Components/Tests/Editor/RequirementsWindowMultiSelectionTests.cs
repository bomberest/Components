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
    public sealed class RequirementsWindowMultiSelectionTests
    {
        private string folder;
        private WeaponAsset[] assets;
        private ComponentRequirementsProfile profile;
        private ComponentRequirementsWindow window;
        private ListView List => window.rootVisualElement.Q<ListView>();
        private VisualElement Details => window.rootVisualElement.Q(className: "acmp-requirements-details");

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            var name = "WindowSelectionTest_" + Guid.NewGuid().ToString("N");
            folder = "Assets/" + name;
            AssetDatabase.CreateFolder("Assets", name);
            assets = Enumerable.Range(0, 4).Select(i =>
            {
                var asset = ScriptableObject.CreateInstance<WeaponAsset>();
                asset.Components.Add<Cost>().Amount = i;
                asset.Components.Add<TitleLocalization>().Key = "title_" + i;
                if (i == 3) asset.Components.Add<View>();
                AssetDatabase.CreateAsset(asset, folder + (i < 2 ? "/GroupA" : "/GroupB") + i + ".asset");
                return asset;
            }).ToArray();
            profile = ScriptableObject.CreateInstance<ComponentRequirementsProfile>();
            using (var serialized = new SerializedObject(profile))
            {
                serialized.FindProperty("_assetScript").objectReferenceValue = MonoScript.FromScriptableObject(assets[0]);
                var required = serialized.FindProperty("_requiredTypes");
                required.arraySize = 1;
                required.GetArrayElementAtIndex(0).stringValue = typeof(View).AssemblyQualifiedName;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            ComponentRequirementsWindow.Open(profile);
            window = EditorWindow.GetWindow<ComponentRequirementsWindow>();
            window.rootVisualElement.Q<ToolbarSearchField>().value = folder;
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null) window.Close();
            if (profile != null && !EditorUtility.IsPersistent(profile)) Object.DestroyImmediate(profile);
            if (folder != null) AssetDatabase.DeleteAsset(folder);
        }

        [UnityTest]
        public IEnumerator SelectionButtonsRespectFiltersAndNoneSurvivesRefresh()
        {
            yield return WaitFor(() => List.itemsSource.Count == 4);
            Assert.AreEqual(SelectionType.Multiple, List.selectionType);
            Click(window.rootVisualElement.Q<Button>("selectAll"));
            Assert.AreEqual(4, List.selectedIndices.Count());
            List.SetSelection(new[] { 0, 2 });
            Click(window.rootVisualElement.Q<Button>("selectInvert"));
            CollectionAssert.AreEqual(new[] { 1, 3 }, List.selectedIndices);
            Click(window.rootVisualElement.Q<Button>("selectNone"));
            Click(window.rootVisualElement.Query<Button>().ToList().Single(button => button.text == "Refresh"));
            Assert.IsEmpty(List.selectedIndices);
            Assert.IsEmpty(Details.Query<IntegerField>().ToList());
            window.rootVisualElement.Q<ToolbarSearchField>().value = folder + "/GroupA";
            Click(window.rootVisualElement.Q<Button>("selectAll"));
            Assert.AreEqual(2, List.selectedIndices.Count());
            CollectionAssert.AreEquivalent(assets.Take(2), List.selectedItems.Cast<ComponentRequirementsValidator.Result>().Select(result => result.Asset));
            List.SetSelection(new[] { 0 });
            Click(window.rootVisualElement.Q<Button>("selectInvert"));
            CollectionAssert.AreEqual(new[] { 1 }, List.selectedIndices);
            window.rootVisualElement.Q<ToolbarSearchField>().value = folder;
            Click(window.rootVisualElement.Query<Button>().ToList().Single(button => button.text == "Refresh"));
            CollectionAssert.AreEqual(new[] { assets[1] }, List.selectedItems.Cast<ComponentRequirementsValidator.Result>().Select(result => result.Asset));
        }

        [UnityTest]
        public IEnumerator SingleAndMultipleShareLayoutAndValidationOpensCurrentSelection()
        {
            AssetDatabase.CreateAsset(profile, folder + "/Profile.asset");
            List.SetSelection(new[] { 0 });
            yield return WaitFor(() => Details.Q(className: "acmp-inspector") != null
                && Details.Query<VisualElement>(className: "acmp-row").ToList().Count == 2);
            var singleGroups = Details.Query<Foldout>(className: "acmp-group").ToList().Select(item => item.text).ToArray();
            Assert.IsNotNull(Details.Q(className: "acmp-required-missing-row"));
            List.SetSelection(new[] { 0, 1 });
            yield return WaitFor(() => Details.Query<VisualElement>(className: "acmp-row").ToList().Count == 2);
            CollectionAssert.AreEqual(singleGroups, Details.Query<Foldout>(className: "acmp-group").ToList().Select(item => item.text));
            Assert.IsNotNull(Details.Q(className: "acmp-required-missing-row"));

            var inspectorWindow = ScriptableObject.CreateInstance<RequirementsDrawerTestWindow>();
            using (var serialized = new SerializedObject(new Object[] { assets[0], assets[2] }))
                try
                {
                    var property = serialized.FindProperty("_components");
                    property.isExpanded = true;
                    inspectorWindow.rootVisualElement.Add(new ComponentsDrawer().CreatePropertyGUI(property));
                    inspectorWindow.ShowUtility();
                    var validation = inspectorWindow.rootVisualElement.Q<Button>("openValidation");
                    yield return WaitFor(() => validation != null && validation.worldBound.width > 0);
                    Click(validation);
                    yield return WaitFor(() => List.selectedItems.Cast<ComponentRequirementsValidator.Result>()
                        .Select(result => result.Asset).SequenceEqual(new Object[] { assets[0], assets[2] }));
                    Assert.AreSame(profile, window.rootVisualElement.Q<ObjectField>().value);
                }
                finally { inspectorWindow.Close(); }
        }

        [UnityTest]
        public IEnumerator SelectedObjectsAcceptKeyboardEditsAndBatchRequirementRepairs()
        {
            yield return WaitFor(() => List.itemsSource.Count == 4);
            List.SetSelection(new[] { 0, 2 });
            VisualElement row = null;
            yield return WaitFor(() => (row = Details.Query<VisualElement>(className: "acmp-row").ToList()
                .FirstOrDefault(item => item.userData as Type == typeof(Cost))) != null);
            row.Q<Foldout>().value = true;
            IntegerField amount = null;
            yield return WaitFor(() => (amount = row.Q<IntegerField>()) != null);
            Assert.IsTrue(amount.enabledInHierarchy);
            Assert.IsTrue(amount.showMixedValue);
            amount.isDelayed = true;
            amount.Focus();
            amount.SelectAll();
            yield return null;
            var input = amount.panel.focusController.focusedElement as VisualElement;
            Assert.IsTrue(input == amount || amount.Contains(input));
            SendKey(input, KeyCode.Alpha4, '4');
            SendKey(input, KeyCode.Alpha2, '2');
            SendKey(input, KeyCode.Return, '\n');
            yield return WaitFor(() => Cost(assets[0]) == 42 && Cost(assets[2]) == 42);
            Assert.AreEqual(1, Cost(assets[1]));
            Assert.AreEqual(3, Cost(assets[3]));
            for (var i = 0; i < assets.Length; i++)
                Assert.AreEqual("title_" + i, assets[i].Components.Components.OfType<TitleLocalization>().Single().Key);
            Click(window.rootVisualElement.Query<Button>().ToList().Single(button => button.text == "Refresh"));
            CollectionAssert.AreEqual(new[] { 0, 2 }, List.selectedIndices);
            Assert.IsNotNull(row.panel, "Refreshing status must preserve the component editor and keyboard focus.");
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            Assert.AreEqual(0, Cost(assets[0]));
            Assert.AreEqual(2, Cost(assets[2]));
            Undo.PerformRedo();
            Assert.AreEqual(42, Cost(assets[2]));

            window.rootVisualElement.Q<Toggle>(className: "acmp-problems-filter").value = true;
            Click(window.rootVisualElement.Q<Button>("selectAll"));
            yield return WaitFor(() => Details.Q(className: "acmp-required-missing-row") != null);
            Assert.AreEqual(3, List.selectedIndices.Count());
            var repair = Details.Q(className: "acmp-required-missing-row").Q<Button>();
            yield return WaitFor(() => repair.worldBound.width > 0 && repair.worldBound.height > 0);
            Assert.IsTrue(repair.enabledInHierarchy);
            Click(repair);
            Assert.IsTrue(assets.All(asset => asset.Components.Has<View>()), "The Add click must repair every selected object before refreshing the list.");
            yield return WaitFor(() => List.itemsSource.Count == 0);
            Assert.IsTrue(assets.All(asset => asset.Components.Has<View>()));
            Assert.IsEmpty(List.selectedIndices);
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            yield return WaitFor(() => List.itemsSource.Count == 3);
            Assert.IsFalse(assets[0].Components.Has<View>());
            Assert.IsFalse(assets[1].Components.Has<View>());
            Assert.IsFalse(assets[2].Components.Has<View>());
            Assert.IsTrue(assets[3].Components.Has<View>());
            Assert.IsEmpty(List.selectedIndices, "Refresh must not select unrelated objects after repairs change the filtered list.");
        }

        private static int Cost(WeaponAsset asset) => asset.Components.Components.OfType<Cost>().Single().Amount;
        private static IEnumerator WaitFor(Func<bool> condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            var deadline = EditorApplication.timeSinceStartup + 5;
            while (!condition() && EditorApplication.timeSinceStartup < deadline) yield return null;
            Assert.IsTrue(condition(), $"The expected UI state was not reached at test line {line}.");
        }
        private static void Click(Button button)
        {
            using (var evt = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
            using (var evt = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
        }
        private static void SendKey(VisualElement input, KeyCode key, char character)
        {
            using (var evt = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = key, character = character })) input.SendEvent(evt);
            using (var evt = KeyUpEvent.GetPooled(new Event { type = EventType.KeyUp, keyCode = key, character = character })) input.SendEvent(evt);
        }
    }
}
