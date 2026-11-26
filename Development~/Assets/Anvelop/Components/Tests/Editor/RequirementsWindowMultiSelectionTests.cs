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
        private ListView List => window.rootVisualElement.Q<ListView>("validationList");
        private ListView Profiles => window.rootVisualElement.Q<ListView>("validationProfiles");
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
                asset.ComponentsContainer.Add<Cost>().Amount = i;
                asset.ComponentsContainer.Add<TempTitleLocalization>().Value = "title_" + i;
                if (i == 3) asset.ComponentsContainer.Add<View>();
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
        public IEnumerator SelectionMenuRespectsFiltersAndNoneSurvivesRefresh()
        {
            yield return WaitFor(() => List.itemsSource.Count == 4);
            Assert.AreEqual(SelectionType.Multiple, List.selectionType);
            ExecuteMenu("Selection", "All objects");
            Assert.AreEqual(4, List.selectedIndices.Count());
            List.SetSelection(new[] { 0, 2 });
            ExecuteMenu("Selection", "Invert objects");
            CollectionAssert.AreEqual(new[] { 1, 3 }, List.selectedIndices);
            ExecuteMenu("Selection", "No objects");
            Click(window.rootVisualElement.Query<Button>().ToList().Single(button => button.text == "Refresh"));
            Assert.IsEmpty(List.selectedIndices);
            Assert.IsEmpty(Details.Query<IntegerField>().ToList());
            window.rootVisualElement.Q<ToolbarSearchField>().value = folder + "/GroupA";
            ExecuteMenu("Selection", "All objects");
            Assert.AreEqual(2, List.selectedIndices.Count());
            CollectionAssert.AreEquivalent(assets.Take(2), List.selectedItems.Cast<ComponentRequirementsValidator.Result>().Select(result => result.Asset));
            List.SetSelection(new[] { 0 });
            ExecuteMenu("Selection", "Invert objects");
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
                    var property = serialized.FindProperty("_componentsContainer");
                    property.isExpanded = true;
                    inspectorWindow.rootVisualElement.Add(new ComponentsDrawer().CreatePropertyGUI(property));
                    inspectorWindow.ShowUtility();
                    var validation = inspectorWindow.rootVisualElement.Q<Button>("openValidation");
                    yield return WaitFor(() => validation != null && validation.worldBound.width > 0);
                    Click(validation);
                    yield return WaitFor(() => List.selectedItems.Cast<ComponentRequirementsValidator.Result>()
                        .Select(result => result.Asset).SequenceEqual(new Object[] { assets[0], assets[2] }));
                    Assert.AreSame(profile, Profiles.selectedItem);
                }
                finally { inspectorWindow.Close(); }
        }

        [UnityTest]
        public IEnumerator InspectorButtons_OpenMatchingProfileAndTabDirectly_WithoutLosingMultiSelection()
        {
            AssetDatabase.CreateAsset(profile, folder + "/Profile.asset");
            var second = Object.Instantiate(profile);
            AssetDatabase.CreateAsset(second, folder + "/SecondProfile.asset");
            var unrelated = Object.Instantiate(profile);
            using (var serialized = new SerializedObject(unrelated))
            {
                serialized.FindProperty("_assetScript").objectReferenceValue = null;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.CreateAsset(unrelated, folder + "/Unrelated.asset");
            ComponentRequirementsWindow.Open(second);
            window.rootVisualElement.Q<ToolbarSearchField>().value = "hide_everything";
            window.rootVisualElement.Q<Toggle>("onlyProblems").value = true;
            var inspectorWindow = ScriptableObject.CreateInstance<RequirementsDrawerTestWindow>();
            using (var serialized = new SerializedObject(new Object[] { assets[0], assets[2] }))
                try
                {
                    var property = serialized.FindProperty("_componentsContainer");
                    property.isExpanded = true;
                    inspectorWindow.rootVisualElement.Add(new ComponentsDrawer().CreatePropertyGUI(property));
                    inspectorWindow.ShowUtility();
                    var requirements = inspectorWindow.rootVisualElement.Q<Button>("openRequirements");
                    yield return WaitFor(() => requirements.worldBound.width > 0);
                    Click(requirements);
                    yield return WaitFor(() => window.rootVisualElement.Q<Button>("validationRequirementsTab")
                        .ClassListContains("acmp-inspector-tab-active"));
                    Assert.AreSame(second, Profiles.selectedItem, "Keep the already chosen matching profile.");
                    CollectionAssert.Contains(Profiles.itemsSource, profile);
                    CollectionAssert.Contains(Profiles.itemsSource, second);
                    CollectionAssert.Contains(Profiles.itemsSource, unrelated, "Opening from an SO keeps all project profiles visible.");
                    CollectionAssert.AreEquivalent(new Object[] { assets[0], assets[2] }, List.selectedItems
                        .Cast<ComponentRequirementsValidator.Result>().Select(result => result.Asset));
                    Assert.AreEqual("", window.rootVisualElement.Q<ToolbarSearchField>().value);
                    Assert.IsFalse(window.rootVisualElement.Q<Toggle>("onlyProblems").value);
                    Assert.IsNotNull(window.rootVisualElement.Q("validationConfiguration").Q<ObjectField>("parentProfilePicker"));
                    window.CreateGUI();
                    Assert.AreSame(second, Profiles.selectedItem);
                    CollectionAssert.Contains(Profiles.itemsSource, unrelated);
                    Click(inspectorWindow.rootVisualElement.Q<Button>("openValidation"));
                    yield return WaitFor(() => window.rootVisualElement.Q<Button>("validationObjectsTab")
                        .ClassListContains("acmp-inspector-tab-active"));
                    Assert.AreSame(second, Profiles.selectedItem);
                    CollectionAssert.AreEquivalent(new Object[] { assets[0], assets[2] }, List.selectedItems
                        .Cast<ComponentRequirementsValidator.Result>().Select(result => result.Asset));
                }
                finally { inspectorWindow.Close(); }
        }

        [UnityTest]
        public IEnumerator Navigation_WithoutMatchingProfiles_ShowsObjectsAndEditableComponentsWithoutCreatingAssets()
        {
            AssetDatabase.CreateAsset(profile, folder + "/UnrelatedProfile.asset");
            var owner = ScriptableObject.CreateInstance<ComponentsBasicAsset>();
            owner.Components.Add<Cost>().Amount = 42;
            AssetDatabase.CreateAsset(owner, folder + "/Owner.asset");
            var empty = ScriptableObject.CreateInstance<ComponentsBasicAsset>();
            AssetDatabase.CreateAsset(empty, folder + "/Empty Default.asset");
            var assetPaths = AssetDatabase.FindAssets("", new[] { folder });
            // This context deliberately has no profile, while the window has an unrelated one.
            ComponentRequirementsNavigation.OpenFor(owner, "_componentsContainer");
            yield return null;
            CollectionAssert.Contains(Profiles.itemsSource, profile);
            Assert.IsNull(Profiles.selectedItem);
            CollectionAssert.AreEqual(new Object[] { owner }, List.itemsSource.Cast<ComponentRequirementsValidator.Result>().Select(result => result.Asset));
            var configuration = window.rootVisualElement.Q("validationConfiguration");
            Assert.IsFalse(configuration.ClassListContains("acmp-hidden"));
            Assert.IsNotNull(configuration.Query<Button>().ToList().Single(button => button.text == "New profile"));
            window.CreateGUI();
            CollectionAssert.Contains(Profiles.itemsSource, profile);
            ComponentRequirementsNavigation.OpenValidation(new Object[] { owner }, "_componentsContainer");
            Assert.IsTrue(window.rootVisualElement.Q<Button>("validationObjectsTab").ClassListContains("acmp-inspector-tab-active"));
            CollectionAssert.Contains(Profiles.itemsSource, profile);
            Assert.IsNull(Profiles.selectedItem, "An unrelated profile is visible but must not be applied automatically.");
            Assert.IsTrue(window.rootVisualElement.Q<Button>("validationRequirementsTab").enabledSelf);
            yield return WaitFor(() => Details.Q<IntegerField>()?.value == 42);
            Assert.IsNotNull(Details.Q<HelpBox>("validationNoRequirements"));
            Assert.IsTrue(Details.Q<IntegerField>().enabledInHierarchy);
            Details.Q<IntegerField>().value = 57;
            yield return WaitFor(() => owner.Components.Entries.OfType<Cost>().Single().Amount == 57);
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            yield return WaitFor(() => owner.Components.Entries.OfType<Cost>().Single().Amount == 42);
            window.CreateGUI();
            CollectionAssert.AreEqual(new Object[] { owner }, List.selectedItems.Cast<ComponentRequirementsValidator.Result>().Select(result => result.Asset));
            ExecuteMenu("Selection", "No objects");
            ExecuteMenu("File", "Refresh");
            Assert.IsEmpty(List.selectedIndices);
            Assert.AreEqual(1, List.itemsSource.Count, "Refresh must keep the navigation context even after clearing selection.");
            ComponentRequirementsNavigation.OpenValidation(new Object[] { empty }, "_componentsContainer");
            yield return WaitFor(() => Details.Q<HelpBox>("validationNoRequirements") != null);
            CollectionAssert.AreEqual(new Object[] { empty }, List.selectedItems.Cast<ComponentRequirementsValidator.Result>().Select(result => result.Asset));
            Assert.IsNotNull(Details.Q(className: "acmp-inspector"), "An empty asset still needs its component editor and Add action.");
            yield return WaitFor(() => List.Query<Label>("assetStatus").ToList().Any(label => label.text == "No requirements"));
            ComponentRequirementsNavigation.OpenValidation(new Object[] { owner, empty }, "_componentsContainer");
            yield return WaitFor(() => Details.Q<IntegerField>()?.value == 42);
            CollectionAssert.AreEquivalent(new Object[] { owner, empty }, List.selectedItems.Cast<ComponentRequirementsValidator.Result>().Select(result => result.Asset));
            CollectionAssert.AreEquivalent(assetPaths, AssetDatabase.FindAssets("", new[] { folder }),
                "Opening navigation must not create a profile or modify project assets.");
            ComponentRequirementsWindow.OpenWindow();
            Assert.That(Profiles.itemsSource, Contains.Item(profile), "Opening from Tools restores the full profile list.");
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
                Assert.AreEqual("title_" + i, assets[i].ComponentsContainer.Entries.OfType<TempTitleLocalization>().Single().Value);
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
            ExecuteMenu("Selection", "All objects");
            yield return WaitFor(() => Details.Q(className: "acmp-required-missing-row") != null);
            Assert.AreEqual(3, List.selectedIndices.Count());
            var repair = Details.Q(className: "acmp-required-missing-row").Q<Button>();
            yield return WaitFor(() => repair.worldBound.width > 0 && repair.worldBound.height > 0);
            Assert.IsTrue(repair.enabledInHierarchy);
            Click(repair);
            Assert.IsTrue(assets.All(asset => asset.ComponentsContainer.Has<View>()), "The Add click must repair every selected object before refreshing the list.");
            yield return WaitFor(() => List.itemsSource.Count == 0);
            Assert.IsTrue(assets.All(asset => asset.ComponentsContainer.Has<View>()));
            Assert.IsEmpty(List.selectedIndices);
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            yield return WaitFor(() => List.itemsSource.Count == 3);
            Assert.IsFalse(assets[0].ComponentsContainer.Has<View>());
            Assert.IsFalse(assets[1].ComponentsContainer.Has<View>());
            Assert.IsFalse(assets[2].ComponentsContainer.Has<View>());
            Assert.IsTrue(assets[3].ComponentsContainer.Has<View>());
            Assert.IsEmpty(List.selectedIndices, "Refresh must not select unrelated objects after repairs change the filtered list.");
        }

        private static int Cost(WeaponAsset asset) => asset.ComponentsContainer.Entries.OfType<Cost>().Single().Amount;
        private void ExecuteMenu(string title, string actionName)
        {
            var action = window.rootVisualElement.Q<ToolbarMenu>("validationMenu:" + title).menu.MenuItems()
                .OfType<DropdownMenuAction>().Single(item => item.name == actionName);
            action.UpdateActionStatus(null);
            Assert.IsFalse((action.status & DropdownMenuAction.Status.Disabled) != 0, actionName + " should be available.");
            action.Execute();
        }

        [UnityTest]
        public IEnumerator CompactLayout_GroupsActionsAndFitsMinimumWidth_WithCountsAtBottom()
        {
            window.position = new Rect(80, 80, 680, 480);
            yield return WaitFor(() => window.rootVisualElement.Q("validationStatusBar").worldBound.width > 0);
            yield return null;
            var root = window.rootVisualElement;
            var bar = root.Q("validationMenuBar");
            var tools = root.Q("validationMenuTools");
            CollectionAssert.AreEqual(new[] { "File", "Edit", "Selection", "View", "Help" },
                bar.Children().OfType<ToolbarMenu>().Select(menu => menu.text));
            Assert.AreSame(bar, tools.parent);
            Assert.IsNull(root.Q<ObjectField>("validationProfile"));
            Assert.AreSame(tools, root.Q<Button>("validationRefresh").parent);
            Assert.Greater(tools.worldBound.xMin, bar.worldBound.center.x);
            Assert.LessOrEqual(tools.worldBound.xMax, bar.worldBound.xMax + 1);
            Assert.IsNull(root.Q<Button>("selectAll"));
            Assert.AreSame(root.Q("validationStatusBar"), root.Q("validationSelectionSummary").parent);
            Assert.AreSame(root.Q("validationStatusBar"), root.Q("validationSummary").parent);
            Assert.IsTrue(root.Q("validationConfiguration").ClassListContains("acmp-hidden"));
            Assert.IsFalse(root.Q<ToolbarMenu>("validationMenu:View").menu.MenuItems()
                .OfType<DropdownMenuAction>().Any(item => item.name == "Profile settings"));
            Click(root.Q<Button>("validationRequirementsTab"));
            Assert.IsFalse(root.Q("validationConfiguration").ClassListContains("acmp-hidden"));
            Assert.IsNotNull(root.Q("validationConfiguration").Q<InspectorElement>());
            Click(root.Q<Button>("validationObjectsTab"));
            Assert.IsTrue(root.Q("validationConfiguration").ClassListContains("acmp-hidden"));
            List.SetSelection(new[] { 0, 2 });
            Assert.AreEqual("2 selected", root.Q<Label>("validationSelectionSummary").text);
            var previousSelection = Selection.objects;
            try { ExecuteMenu("Selection", "Select in Unity"); CollectionAssert.AreEquivalent(new Object[] { assets[0], assets[2] }, Selection.objects); }
            finally { Selection.objects = previousSelection; }
            Assert.AreEqual(28, List.fixedItemHeight);
            Assert.AreSame(profile, Profiles.selectedItem);
            yield return null;
            var profilesPane = root.Q("validationProfilesPane");
            var results = root.Q("validationResults");
            var inspector = root.Q("validationInspector");
            var workspace = root.Q("validationWorkspace");
            Assert.LessOrEqual(profilesPane.worldBound.xMax, results.worldBound.xMin + 1);
            Assert.LessOrEqual(results.worldBound.xMax, inspector.worldBound.xMin + 1);
            Assert.LessOrEqual(inspector.worldBound.xMax, root.worldBound.xMax + 1,
                $"All three panes fit the minimum window width. Root {root.worldBound}; workspace {workspace.worldBound}; profiles {profilesPane.worldBound}; results {results.worldBound}; inspector {inspector.worldBound}; inner {results.parent.worldBound}; widths {results.resolvedStyle.width}, {inspector.resolvedStyle.width}; margins {inspector.resolvedStyle.marginLeft}, {inspector.resolvedStyle.marginRight}.");
        }

        [UnityTest]
        public IEnumerator FiltersSurviveGUIRecreation_AndEmptyResultsExplainTheFilter()
        {
            yield return WaitFor(() => List.itemsSource.Count == 4);
            window.rootVisualElement.Q<ToolbarSearchField>().value = folder + " GroupB";
            ExecuteMenu("View", "Only problems");
            Assert.AreEqual(1, List.itemsSource.Count);
            List.SetSelection(new[] { 0 });
            window.CreateGUI();
            yield return null;
            Assert.AreEqual(folder + " GroupB", window.rootVisualElement.Q<ToolbarSearchField>().value);
            Assert.IsTrue(window.rootVisualElement.Q<Toggle>("onlyProblems").value);
            CollectionAssert.AreEqual(new[] { assets[2] }, List.selectedItems.Cast<ComponentRequirementsValidator.Result>().Select(result => result.Asset));
            var view = window.rootVisualElement.Q<ToolbarMenu>("validationMenu:View");
            var onlyProblems = view.menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Only problems");
            onlyProblems.UpdateActionStatus(null);
            Assert.IsTrue((onlyProblems.status & DropdownMenuAction.Status.Checked) != 0);
            window.rootVisualElement.Q<ToolbarSearchField>().value = "unknown_unique_object";
            var empty = window.rootVisualElement.Q<Label>("validationEmptyResults");
            Assert.IsFalse(empty.ClassListContains("acmp-hidden"));
            StringAssert.Contains("filters", empty.text);
            Assert.IsEmpty(List.selectedIndices);
            window.rootVisualElement.Q<ToolbarSearchField>().value = folder;
            Assert.IsTrue(empty.ClassListContains("acmp-hidden"));
            Assert.IsEmpty(List.selectedIndices, "Filtering must not replace a cleared selection with unrelated objects.");
            ComponentRequirementsWindow.OpenForSelection(profile, new Object[] { assets[3] });
            Assert.IsFalse(window.rootVisualElement.Q<ToolbarToggle>("onlyProblems").value);
            Assert.IsFalse(window.rootVisualElement.Q<ToolbarToggle>("onlyProblems").ClassListContains("acmp-validation-problems-active"));
            Assert.AreEqual("", window.rootVisualElement.Q<ToolbarSearchField>().value);
            CollectionAssert.AreEqual(new[] { assets[3] }, List.selectedItems.Cast<ComponentRequirementsValidator.Result>().Select(result => result.Asset));
        }

        [UnityTest]
        public IEnumerator ProfilesList_SelectsSavedAssets_PreservesSelection_AndTracksAssetChanges()
        {
            AssetDatabase.CreateAsset(profile, folder + "/Requirements11.asset");
            var second = Object.Instantiate(profile);
            using (var serialized = new SerializedObject(second))
            {
                serialized.FindProperty("_requiredTypes").GetArrayElementAtIndex(0).stringValue = typeof(Cost).AssemblyQualifiedName;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.CreateAsset(second, folder + "/Requirements2.asset");
            ExecuteMenu("File", "Refresh");
            Assert.AreSame(profile, Profiles.selectedItem);
            CollectionAssert.AreEqual(new[] { second, profile }, Profiles.itemsSource.Cast<ComponentRequirementsProfile>()
                .Where(item => item == profile || item == second));
            List.SetSelection(new[] { 2 });
            Profiles.SetSelection(Profiles.itemsSource.IndexOf(second));
            Assert.AreSame(second, Profiles.selectedItem);
            Assert.IsTrue(List.itemsSource.Cast<ComponentRequirementsValidator.Result>().All(result => result.IsValid));
            Assert.IsNull(Details.Q(className: "acmp-required-missing-row"));
            Assert.AreEqual(folder, window.rootVisualElement.Q<ToolbarSearchField>().value);
            window.CreateGUI();
            yield return null;
            Assert.AreSame(second, Profiles.selectedItem);
            var third = Object.Instantiate(second);
            AssetDatabase.CreateAsset(third, folder + "/Requirements3.asset");
            yield return WaitFor(() => Profiles.itemsSource.Contains(third));
            Assert.AreSame(second, Profiles.selectedItem, "Adding another profile must not change the active one.");
            Assert.AreEqual("", AssetDatabase.RenameAsset(folder + "/Requirements2.asset", "Requirements20"));
            yield return WaitFor(() => Profiles.itemsSource.IndexOf(second) > Profiles.itemsSource.IndexOf(profile));
            Assert.AreSame(second, Profiles.selectedItem, "Renames preserve selection by asset identity.");
            AssetDatabase.DeleteAsset(folder + "/Requirements20.asset");
            yield return WaitFor(() => !Profiles.itemsSource.Contains(second));
            Assert.IsNotNull(Profiles.selectedItem, "Deleting the active profile selects a remaining profile.");
            Assert.IsNull(window.rootVisualElement.Q<ObjectField>("validationProfile"));
        }

        [UnityTest]
        public IEnumerator InheritancePath_NavigatesAncestors_AndUpdatesAfterUndo()
        {
            AssetDatabase.CreateAsset(profile, folder + "/WeaponRequirements.asset");
            var root = CreateProfileAsset("RootRequirements", typeof(Cost));
            var parent = CreateProfileAsset("GunRequirements", typeof(TempTitleLocalization), root);
            SetParent(profile, parent);
            ExecuteMenu("File", "Refresh");
            CollectionAssert.AreEqual(new[] { root, parent, profile }, InheritanceProfiles());
            var path = window.rootVisualElement.Q<ScrollView>("validationInheritance");
            Assert.AreEqual(2, path.Query<Button>(className: "acmp-validation-ancestor").ToList().Count);
            var button = path.Query<Button>(className: "acmp-validation-ancestor").ToList().Single(item => item.userData == parent);
            yield return WaitFor(() => button.worldBound.width > 0);
            var height = path.worldBound.height;
            Assert.AreEqual(28, height, 0.1f);
            var currentLabel = path.Q<Label>(className: "acmp-validation-inheritance-current");
            Assert.AreEqual(button.resolvedStyle.fontSize, currentLabel.resolvedStyle.fontSize);
            foreach (var separator in path.Query<Label>(className: "acmp-validation-inheritance-separator").ToList())
            {
                Assert.AreEqual(20, separator.worldBound.width, 0.1f, "Separators have enough space on both sides.");
                Assert.AreEqual(button.worldBound.center.y, separator.worldBound.center.y, 0.1f);
            }
            Assert.AreEqual(button.worldBound.center.y, currentLabel.worldBound.center.y, 0.1f);
            Click(button);
            Assert.AreSame(parent, Profiles.selectedItem);
            CollectionAssert.AreEqual(new[] { root, parent }, InheritanceProfiles());
            Assert.IsTrue(List.itemsSource.Cast<ComponentRequirementsValidator.Result>().All(result => result.IsValid));
            Assert.AreEqual(folder, window.rootVisualElement.Q<ToolbarSearchField>().value);
            button = path.Query<Button>(className: "acmp-validation-ancestor").ToList().Single();
            yield return null;
            Click(button);
            Assert.AreSame(root, Profiles.selectedItem);
            CollectionAssert.AreEqual(new[] { root }, InheritanceProfiles());
            Assert.IsEmpty(path.Query<Button>(className: "acmp-validation-ancestor").ToList());
            yield return null;
            Assert.AreEqual(height, path.worldBound.height, 0.1f, "A single profile keeps the same path height.");
            ComponentRequirementsWindow.Open(profile);
            CollectionAssert.AreEqual(new[] { root, parent, profile }, InheritanceProfiles());
            using (var serialized = new SerializedObject(profile))
            {
                serialized.FindProperty("_parent").objectReferenceValue = root;
                serialized.ApplyModifiedProperties();
            }
            ExecuteMenu("File", "Refresh");
            CollectionAssert.AreEqual(new[] { root, profile }, InheritanceProfiles());
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            yield return WaitFor(() => InheritanceProfiles().SequenceEqual(new[] { root, parent, profile }));
            window.position = new Rect(80, 80, 680, 480);
            parent.name = new string('P', 120);
            ExecuteMenu("File", "Refresh");
            path = window.rootVisualElement.Q<ScrollView>("validationInheritance");
            yield return WaitFor(() => path.horizontalScroller.highValue > 0);
            Assert.AreEqual(height, path.worldBound.height, 0.1f, "Long paths scroll horizontally without changing the row height.");
        }

        [UnityTest]
        public IEnumerator ProfileRoles_ExcludeParentFromAutomaticValidation_KeepInheritanceAndSupportUndo()
        {
            var parent = CreateProfileAsset("GunRequirements", typeof(Speed));
            using (var serialized = new SerializedObject(parent))
            {
                serialized.FindProperty("_role").enumValueIndex = (int)ComponentRequirementsProfile.ProfileRole.RequirementsOnly;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            SetParent(profile, parent);
            AssetDatabase.CreateAsset(profile, folder + "/WeaponRequirements.asset");
            CollectionAssert.AreEqual(new[] { profile }, ComponentRequirementsNavigation.FindProfiles(typeof(WeaponAsset), "_componentsContainer"));
            CollectionAssert.AreEquivalent(new[] { typeof(Speed), typeof(View) }, ComponentsDrawer.GetRequirementsStatus(assets[0], "_componentsContainer").missing);
            Assert.IsEmpty(ComponentRequirementsValidator.Scan(parent));
            ComponentRequirementsWindow.Open(parent);
            yield return null;
            Assert.AreSame(parent, Profiles.selectedItem);
            Assert.IsEmpty(List.itemsSource);
            Assert.IsTrue(window.rootVisualElement.Q<Button>("validationRequirementsTab").ClassListContains("acmp-inspector-tab-active"));
            Assert.IsFalse(window.rootVisualElement.Q<Button>("validationObjectsTab").enabledSelf);
            StringAssert.Contains("children only", window.rootVisualElement.Q<Label>("validationEmptyResults").text);
            var role = window.rootVisualElement.Q<PopupField<ComponentRequirementsProfile.ProfileRole>>("profileRolePicker");
            var script = window.rootVisualElement.Q<PopupField<MonoScript>>("assetScriptPicker");
            Assert.IsTrue(script.ClassListContains("acmp-hidden"));
            var storedScript = script.value;
            role.value = ComponentRequirementsProfile.ProfileRole.Validation;
            yield return WaitFor(() => List.itemsSource.Count >= assets.Length);
            Assert.IsTrue(parent.IsValidationProfile);
            Assert.IsFalse(script.ClassListContains("acmp-hidden"));
            Assert.AreSame(storedScript, script.value);
            Assert.IsTrue(window.rootVisualElement.Q<Button>("validationObjectsTab").enabledSelf);
            CollectionAssert.Contains(ComponentRequirementsNavigation.FindProfiles(typeof(WeaponAsset), "_componentsContainer"), parent);
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            yield return WaitFor(() => !parent.IsValidationProfile && List.itemsSource.Count == 0);
            Assert.IsTrue(script.ClassListContains("acmp-hidden"));
            Assert.AreSame(storedScript, script.value);
            CollectionAssert.AreEqual(new[] { profile }, ComponentRequirementsNavigation.FindProfiles(typeof(WeaponAsset), "_componentsContainer"));
            Undo.PerformRedo();
            yield return WaitFor(() => parent.IsValidationProfile && role.value == ComponentRequirementsProfile.ProfileRole.Validation
                && List.itemsSource.Count >= assets.Length);
            role.value = ComponentRequirementsProfile.ProfileRole.RequirementsOnly;
            ComponentRequirementsNavigation.OpenValidation(new Object[] { assets[0], assets[2] }, "_componentsContainer");
            Assert.AreSame(profile, Profiles.selectedItem, "Opening from an object must choose Weapon, even if Gun was previously selected.");
            CollectionAssert.AreEquivalent(new Object[] { assets[0], assets[2] }, List.selectedItems.Cast<ComponentRequirementsValidator.Result>().Select(result => result.Asset));
            CollectionAssert.Contains(Profiles.itemsSource, parent, "Requirements-only parents remain available for editing in the full list.");
            var ancestor = window.rootVisualElement.Q("validationInheritance").Query<Button>().ToList().Single(button => ReferenceEquals(button.userData, parent));
            yield return WaitFor(() => ancestor.worldBound.width > 0);
            Click(ancestor);
            Assert.AreSame(parent, Profiles.selectedItem);
            Assert.IsEmpty(List.itemsSource);
            Assert.IsTrue(window.rootVisualElement.Q<Button>("validationRequirementsTab").ClassListContains("acmp-inspector-tab-active"));
        }

        [UnityTest]
        public IEnumerator RequirementsTab_EditsSelectedProfile_UpdatesValidationWithUndo_AndOpensDefiningParent()
        {
            AssetDatabase.CreateAsset(profile, folder + "/WeaponRequirements.asset");
            var parent = CreateProfileAsset("ParentRequirements", typeof(Cost));
            SetParent(profile, parent);
            ExecuteMenu("File", "Refresh");
            window.position = new Rect(80, 80, 900, 620);
            List.SetSelection(new[] { 0, 2 });
            Click(window.rootVisualElement.Q<Button>("validationRequirementsTab"));
            ObjectField parentPicker = null;
            var configuration = window.rootVisualElement.Q("validationConfiguration");
            yield return WaitFor(() => (parentPicker = configuration.Q<ObjectField>("parentProfilePicker")) != null && parentPicker.worldBound.width > 0);
            Assert.AreSame(window.rootVisualElement.Q("validationInspector"), configuration.parent);
            Assert.Greater(configuration.worldBound.height, 190, "The profile editor uses the Inspector pane's available height.");
            Assert.IsTrue(Details.ClassListContains("acmp-hidden"));
            CollectionAssert.AreEqual(new[] { 0, 2 }, List.selectedIndices);
            Assert.AreSame(parent, parentPicker.value);
            parentPicker.value = null;
            yield return WaitFor(() => profile.Parent == null && InheritanceProfiles().Length == 1);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            yield return WaitFor(() => profile.Parent == parent && InheritanceProfiles().Length == 2);
            Assert.AreSame(parentPicker, configuration.Q<ObjectField>("parentProfilePicker"), "Refreshing validation preserves the profile editor.");
            EditorWindow picker = null;
            try
            {
                Click(configuration.Query<Button>().ToList().Single(button => button.text == "+ Add"));
                yield return null;
                picker = Resources.FindObjectsOfTypeAll<EditorWindow>().Single(item => item.titleContent.text == "Add Requirement");
                picker.rootVisualElement.Q<ToolbarSearchField>().value = typeof(Speed).FullName;
                picker.rootVisualElement.Q<ListView>().SetSelection(0);
                yield return null;
                Click(picker.rootVisualElement.Query<Button>().ToList().Single(button => button.text == "Add Requirement"));
                yield return WaitFor(() => profile.RequiredTypes.Contains(typeof(Speed).AssemblyQualifiedName)
                    && List.itemsSource.Cast<ComponentRequirementsValidator.Result>().All(result => result.Missing.Contains(typeof(Speed))));
                Assert.IsTrue(window.rootVisualElement.Q<Button>("validationRequirementsTab").ClassListContains("acmp-inspector-tab-active"));
                Assert.IsTrue(assets.All(asset => !asset.ComponentsContainer.Has<Speed>()));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                yield return WaitFor(() => !profile.RequiredTypes.Contains(typeof(Speed).AssemblyQualifiedName)
                    && List.itemsSource.Cast<ComponentRequirementsValidator.Result>().All(result => !result.Missing.Contains(typeof(Speed))));
            }
            finally { if (picker != null) picker.Close(); }
            Click(window.rootVisualElement.Q<Button>("validationObjectsTab"));
            yield return null;
            Assert.IsFalse(Details.ClassListContains("acmp-hidden"));
            CollectionAssert.AreEqual(new[] { 0, 2 }, List.selectedIndices);
            Click(window.rootVisualElement.Q<Button>("validationRequirementsTab"));
            var source = configuration.Query<Button>().ToList().Single(button => button.text == "From " + parent.name);
            yield return WaitFor(() => source.worldBound.width > 0);
            Click(source);
            Assert.AreSame(parent, Profiles.selectedItem);
            Assert.IsTrue(window.rootVisualElement.Q<Button>("validationRequirementsTab").ClassListContains("acmp-inspector-tab-active"));
            Assert.IsNull(configuration.Q<ObjectField>("parentProfilePicker").value);
            Assert.IsTrue(List.itemsSource.Cast<ComponentRequirementsValidator.Result>().All(result => result.IsValid));
            window.CreateGUI();
            yield return null;
            Assert.AreSame(parent, Profiles.selectedItem);
            Assert.IsTrue(window.rootVisualElement.Q<Button>("validationRequirementsTab").ClassListContains("acmp-inspector-tab-active"));
            List.SetSelection(new[] { 1 });
            Assert.IsTrue(window.rootVisualElement.Q<Button>("validationObjectsTab").ClassListContains("acmp-inspector-tab-active"));
        }

        [UnityTest]
        public IEnumerator InheritancePath_ReportsCyclesAndMissingParents_WithoutLooping()
        {
            AssetDatabase.CreateAsset(profile, folder + "/WeaponRequirements.asset");
            var parent = CreateProfileAsset("GunRequirements", typeof(Cost), profile);
            SetParent(profile, parent);
            ExecuteMenu("File", "Refresh");
            var warning = window.rootVisualElement.Q<Label>("validationInheritanceError");
            Assert.AreEqual("Inheritance cycle", warning.text);
            StringAssert.Contains("cycle", warning.tooltip);
            Assert.AreEqual(2, InheritanceProfiles().Length);
            SetParent(profile, null);
            ExecuteMenu("File", "Refresh");
            Assert.IsNull(window.rootVisualElement.Q("validationInheritanceError"));
            SetParent(parent, null);
            SetParent(profile, parent);
            AssetDatabase.SaveAssetIfDirty(profile);
            AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(parent));
            ExecuteMenu("File", "Refresh");
            warning = window.rootVisualElement.Q<Label>("validationInheritanceError");
            Assert.AreEqual("Missing parent", warning.text);
            StringAssert.Contains("Missing parent", warning.tooltip);
            Assert.AreEqual(1, InheritanceProfiles().Length);
            yield return null;
        }

        private ComponentRequirementsProfile[] InheritanceProfiles() => window.rootVisualElement.Q("validationInheritance").Children()
            .Select(element => element.userData).OfType<ComponentRequirementsProfile>().ToArray();

        private ComponentRequirementsProfile CreateProfileAsset(string name, Type requirement, ComponentRequirementsProfile parent = null)
        {
            var result = Object.Instantiate(profile);
            using (var serialized = new SerializedObject(result))
            {
                serialized.FindProperty("_requiredTypes").GetArrayElementAtIndex(0).stringValue = requirement.AssemblyQualifiedName;
                serialized.FindProperty("_parent").objectReferenceValue = parent;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.CreateAsset(result, folder + "/" + name + ".asset");
            return result;
        }

        private static void SetParent(ComponentRequirementsProfile child, ComponentRequirementsProfile parent)
        {
            using (var serialized = new SerializedObject(child))
            {
                serialized.FindProperty("_parent").objectReferenceValue = parent;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        [UnityTest]
        public IEnumerator ThemesFollowTable_AndDoNotRebuildTheSelectedEditor()
        {
            var key = ComponentsTableThemes.PreferenceKey;
            var hadPreference = EditorPrefs.HasKey(key); var previous = EditorPrefs.GetString(key);
            try
            {
                yield return WaitFor(() => List.itemsSource.Count == 4);
                List.SetSelection(new[] { 0 });
                yield return WaitFor(() => Details.Q(className: "acmp-inspector") != null);
                var editor = Details.Q(className: "acmp-inspector");
                var search = window.rootVisualElement.Q<ToolbarSearchField>();
                var problems = window.rootVisualElement.Q<ToolbarToggle>("onlyProblems");
                problems.value = true;
                foreach (var theme in ComponentsTableThemes.Choices)
                {
                    ExecuteMenu("View", "Theme/" + theme.Label);
                    yield return null;
                    Assert.IsTrue(window.rootVisualElement.ClassListContains(theme.ClassName));
                    Assert.AreSame(editor, Details.Q(className: "acmp-inspector"));
                    Assert.AreSame(search, window.rootVisualElement.Q<ToolbarSearchField>());
                    Assert.IsTrue(problems.ClassListContains("acmp-validation-problems-active"));
                    Assert.AreEqual(0f, problems.Q(className: "unity-base-field__input").resolvedStyle.backgroundColor.a, 0.001f,
                        "The filter highlight must cover the entire control without a field background beneath its text.");
                    CollectionAssert.AreEqual(new[] { 0 }, List.selectedIndices);
                    var input = search.Q(className: "unity-text-field__input");
                    Assert.Greater(input.resolvedStyle.backgroundColor.a, 0.9f);
                    if (theme.Light)
                    {
                        Assert.Greater(input.resolvedStyle.backgroundColor.grayscale, 0.8f);
                        Assert.Less(search.resolvedStyle.color.grayscale, 0.6f);
                    }
                }
                ComponentsTableThemes.Set("dracula");
                Assert.IsTrue(window.rootVisualElement.ClassListContains("acmp-theme-dracula"), "Changes from other windows propagate immediately.");
            }
            finally
            {
                ComponentsTableThemes.Set(previous == "" ? "unity" : previous);
                if (!hadPreference) EditorPrefs.DeleteKey(key);
            }
        }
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
