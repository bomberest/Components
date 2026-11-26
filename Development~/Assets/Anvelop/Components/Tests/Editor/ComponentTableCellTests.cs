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
    [Serializable]
    public sealed class TableCellValues : IComponent
    {
        public int amount;
        public string text;
        public bool enabled;
        public float weight;
        public Color tint = Color.red;
        public UnityEngine.Object asset;
        [UnityEngine.Range(1, 5)] public int limited = 2;
    }

    [Serializable]
    public sealed class TableTsvNested { public int number = 7; }

    public enum TableTsvMode { Default, Mode2 }

    [Serializable]
    public sealed class TableTsvProbe : IComponent
    {
        [SerializeReference] public TableTsvNested instance = new TableTsvNested();
        public GameObject prefab;
        public Texture2D texture;
        public Sprite sprite;
        public TableTsvMode mode = TableTsvMode.Mode2;
        public LayerMask mask = 5;
        public char letter = 'я';
    }

    [Serializable]
    public sealed class TableCompositeValues : IComponent
    {
        public AnimationCurve curve = AnimationCurve.EaseInOut(0, 0, 1, 1);
        public Gradient gradient = new Gradient();
        public Vector4 vector4 = new Vector4(1, 2, 3, 4);
        public Vector3 vector3 = new Vector3(5, 6, 7);
    }

    public sealed class ComponentTableCellTests
    {
        private bool hadSimpleViewPreference;
        private bool previousSimpleView;
        private string folder;
        private string previousClipboard;
        private bool hadViewsPreference;
        private string previousViews;
        private WeaponAsset[] assets;
        private ComponentsTableWindow window;
        private MultiColumnListView Table => window.rootVisualElement.Q<MultiColumnListView>();
        private VisualElement Details => window.rootVisualElement.Q("cellEditor");

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            hadSimpleViewPreference = EditorPrefs.HasKey(ComponentsTableWindow.SimpleViewPreferenceKey);
            previousSimpleView = EditorPrefs.GetBool(ComponentsTableWindow.SimpleViewPreferenceKey);
            EditorPrefs.SetBool(ComponentsTableWindow.SimpleViewPreferenceKey, false);
            previousClipboard = EditorGUIUtility.systemCopyBuffer;
            hadViewsPreference = EditorPrefs.HasKey(ComponentsTableWindow.ViewsPreferenceKey);
            previousViews = EditorPrefs.GetString(ComponentsTableWindow.ViewsPreferenceKey);
            EditorPrefs.DeleteKey(ComponentsTableWindow.ViewsPreferenceKey);
            folder = "Assets/CellTest_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring(7));
            assets = Enumerable.Range(0, 4).Select(i =>
            {
                var asset = ScriptableObject.CreateInstance<WeaponAsset>();
                asset.ComponentsContainer.Add<Cost>().Amount = i + 10;
                asset.ComponentsContainer.Add<TempTitleLocalization>().Value = "key_" + i;
                var values = asset.ComponentsContainer.Add<TableCellValues>(); values.amount = 100 + i; values.text = "text_" + i;
                AssetDatabase.CreateAsset(asset, folder + "/Row" + i + ".asset");
                return asset;
            }).ToArray();
            ComponentsTableWindow.OpenFor(new Object[] { assets[0] }, "_componentsContainer");
            window = EditorWindow.GetWindow<ComponentsTableWindow>();
            window.position = new Rect(80, 80, 1300, 700);
            window.rootVisualElement.Q<ToolbarSearchField>("assetFilter").value = folder;
        }

        [TearDown]
        public void TearDown()
        {
            EditorGUIUtility.systemCopyBuffer = previousClipboard;
            if (window != null) window.Close();
            if (hadViewsPreference) EditorPrefs.SetString(ComponentsTableWindow.ViewsPreferenceKey, previousViews);
            else EditorPrefs.DeleteKey(ComponentsTableWindow.ViewsPreferenceKey);
            if (hadSimpleViewPreference) EditorPrefs.SetBool(ComponentsTableWindow.SimpleViewPreferenceKey, previousSimpleView);
            else EditorPrefs.DeleteKey(ComponentsTableWindow.SimpleViewPreferenceKey);
            AssetDatabase.DeleteAsset(folder);
        }

        [UnityTest]
        public IEnumerator ComponentHeaders_ManyComponentsKeepTitlesAlignedAfterRefreshAndScroll()
        {
            window.position = new Rect(40, 40, 1100, 600);
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var pinnedKey = typeof(Cost).FullName + ":_amount";
            Click(Table.Q<Button>("pin:" + pinnedKey));
            yield return WaitFor(() => window.rootVisualElement.Q("pinned:" + pinnedKey) != null);
            assets[0].ComponentsContainer.Add<InspectorVectorsComponent>();
            assets[0].ComponentsContainer.Add<InspectorGeometryComponent>();
            assets[0].ComponentsContainer.Add<InspectorAppearanceComponent>();
            assets[0].ComponentsContainer.Add<InspectorCollectionsComponent>();
            assets[0].ComponentsContainer.Add<InspectorNestedComponent>();
            EditorUtility.SetDirty(assets[0]); window.Refresh(false);
            yield return WaitFor(() => Table.columns.Count > 30);
            Assert.IsTrue(Table.columns.Any(column => column.name == typeof(InspectorNestedComponent).FullName + ":_notes"),
                "TextArea fields must not interrupt column discovery.");
            var scroll = Table.Q<ScrollView>();
            yield return WaitFor(() => scroll.horizontalScroller.highValue > 1000);
            foreach (var simple in new[] { false, true })
            {
                window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = simple;
                foreach (var offset in new[] { 0f, 75f, 500f, 1600f, 3000f, scroll.horizontalScroller.highValue })
                {
                    scroll.horizontalScroller.value = offset;
                    yield return null; yield return null; yield return null;
                    var groups = window.rootVisualElement.Q("componentGroups");
                    var clipLeft = window.rootVisualElement.Q("pinned:" + pinnedKey).worldBound.xMax;
                    var segments = groups.Query<Label>(className: "acmp-table-group").ToList()
                        .Where(label => label.resolvedStyle.display != DisplayStyle.None).ToList();
                    var headers = Table.Query<VisualElement>(className: "unity-multi-column-header__column").ToList();
                    foreach (var header in headers.Where(header => header.resolvedStyle.display != DisplayStyle.None))
                    {
                        var column = Table.columns.First(item => item.name == header.name);
                        var title = header.Q<Label>(className: "acmp-column-title");
                        Assert.AreEqual(column.title.Split(new[] { " · " }, StringSplitOptions.None).Last(), title.text);
                        if (header.name == "asset" || header.worldBound.xMax <= clipLeft || header.worldBound.xMin >= groups.worldBound.xMax) continue;
                        var component = column.title.Split(new[] { " · " }, StringSplitOptions.None).First();
                        var center = (Mathf.Max(header.worldBound.xMin, clipLeft) + Mathf.Min(header.worldBound.xMax, groups.worldBound.xMax)) / 2;
                        var segment = segments.SingleOrDefault(label => label.worldBound.xMin <= center && label.worldBound.xMax >= center);
                        Assert.IsNotNull(segment, column.name + " has no component header at scroll " + offset);
                        Assert.AreEqual(component, segment.text, column.name + " at scroll " + offset);
                        Assert.GreaterOrEqual(segment.worldBound.xMin, clipLeft - 1, component + " title is clipped by pinned columns");
                        Assert.LessOrEqual(segment.worldBound.xMax, groups.worldBound.xMax + 1, component + " exceeds viewport");
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator CompositeEditors_CurveAndGradientPreviewsHaveUsableHeight()
        {
            assets[0].ComponentsContainer.Add<TableCompositeValues>();
            EditorUtility.SetDirty(assets[0]); window.Refresh(false);
            foreach (var path in new[] { "curve", "gradient" })
            {
                Columns(typeof(TableCompositeValues).FullName + ":" + path);
                yield return Ready(assets[0], typeof(TableCompositeValues), path);
                var cell = Cell(assets[0], typeof(TableCompositeValues), path);
                var control = path == "curve" ? (VisualElement)cell.Q<CurveField>() : cell.Q<GradientField>();
                Assert.IsNotNull(control);
                var input = control.Q(className: "unity-base-field__input");
                Assert.IsNotNull(input);
                Assert.GreaterOrEqual(input.resolvedStyle.height, 16, path + " preview height");
                Assert.LessOrEqual(input.worldBound.yMax, cell.worldBound.yMax + 1);
            }
        }

        [UnityTest]
        public IEnumerator CompositeEditors_Vector4FitsOneRow_CommitsAndSupportsUndo()
        {
            var values = assets[0].ComponentsContainer.Add<TableCompositeValues>();
            EditorUtility.SetDirty(assets[0]); window.Refresh(false);
            Columns(typeof(TableCompositeValues).FullName + ":vector4");
            yield return Ready(assets[0], typeof(TableCompositeValues), "vector4");
            var cell = Cell(assets[0], typeof(TableCompositeValues), "vector4");
            var field = cell.Q<Vector4Field>();
            Assert.IsNotNull(field, "Vector4 must use a single-line editor, not a generic foldout.");
            Assert.IsNull(cell.Q<Foldout>());
            foreach (var axis in field.Query<FloatField>().ToList())
            {
                Assert.Greater(axis.Q("unity-text-input").resolvedStyle.width, 20);
                Assert.AreEqual(DisplayStyle.Flex, axis.Q<Label>(className: "unity-base-field__label").resolvedStyle.display);
                Assert.LessOrEqual(axis.worldBound.yMax, cell.worldBound.yMax + 1);
            }
            Undo.IncrementCurrentGroup();
            field.value = new Vector4(10, 20, 30, 40);
            yield return null;
            Assert.IsTrue(assets[0].ComponentsContainer.TryGet<TableCompositeValues>(out values));
            Assert.AreEqual(new Vector4(10, 20, 30, 40), values.vector4);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            yield return null; yield return null;
            Assert.IsTrue(assets[0].ComponentsContainer.TryGet<TableCompositeValues>(out values));
            Assert.AreEqual(new Vector4(1, 2, 3, 4), values.vector4);
            yield return WaitFor(() => field.value == values.vector4);
        }

        [UnityTest]
        public IEnumerator RenameAsset_ContextTargetsClickedRow_PreservesGuidAndReferences()
        {
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var path = AssetDatabase.GetAssetPath(assets[2]); var guid = AssetDatabase.AssetPathToGUID(path);
            Values(0).asset = assets[2]; EditorUtility.SetDirty(assets[0]);
            Table.SetSelection(new[] { 0, 1 });
            var label = Table.Query<Label>(className: "acmp-table-asset-name").ToList().Single(item => item.userData as Object == assets[2]);
            AssetMenu(label).MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Rename…").Execute();
            ComponentTableAssetActionWindow dialog = null;
            try
            {
                yield return WaitFor(() => (dialog = Resources.FindObjectsOfTypeAll<ComponentTableAssetActionWindow>().SingleOrDefault())?.rootVisualElement.Q<Button>("assetActionApply") != null);
                var input = dialog.rootVisualElement.Q<TextField>("assetRenamePattern");
                var apply = dialog.rootVisualElement.Q<Button>("assetActionApply");
                Assert.AreEqual(assets[2].name, input.value);
                input.value = "Row1";
                yield return WaitFor(() => dialog.rootVisualElement.Q<Label>("assetActionError").text.Contains("already exists"));
                Assert.IsFalse(apply.enabledSelf); Assert.AreEqual(path, AssetDatabase.GetAssetPath(assets[2]));
                input.value = "Renamed weapon";
                yield return WaitFor(() => apply.enabledSelf);
                Table.SetSelection(new[] { Table.itemsSource.IndexOf(assets[3]) });
                Click(apply);
                yield return WaitFor(() => AssetDatabase.GetAssetPath(assets[2]) == folder + "/Renamed weapon.asset");
                Assert.AreEqual("Renamed weapon", assets[2].name);
                Assert.AreEqual(guid, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(assets[2])));
                Assert.AreSame(assets[2], Values(0).asset); Assert.AreEqual(12, Cost(2));
                Assert.IsNull(AssetDatabase.LoadMainAssetAtPath(path));
                Assert.IsFalse(System.IO.File.Exists(path)); Assert.IsFalse(System.IO.File.Exists(path + ".meta"));
                CollectionAssert.AreEqual(new[] { assets[2] }, window.GetContext().SelectedAssets);
                CollectionAssert.AreEqual(assets, Table.itemsSource, "Renaming must keep the current row order.");
                Assert.IsTrue(Table.Query<Label>(className: "acmp-table-asset-name").ToList().Any(item => item.text == "Renamed weapon"));
                Assert.IsTrue(window.rootVisualElement.Q("pinnedAssetNames").Query<Label>().ToList().Any(item => item.text == "Renamed weapon"));
            }
            finally { if (dialog != null) dialog.Close(); }
        }

        [UnityTest]
        public IEnumerator AssetNames_TextOperationsPreviewConflicts_AndKeepRowOrderAndReferences()
        {
            var occupied = ScriptableObject.CreateInstance<WeaponAsset>();
            AssetDatabase.CreateAsset(occupied, folder + "/Weapon0.asset"); window.Refresh(true);
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var guids = new[] { assets[0], assets[2] }.Select(asset => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset))).ToArray();
            Table.SetSelection(new[] { assets[0], assets[2] }.Select(asset => Table.itemsSource.IndexOf(asset)));
            var singleRename = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Selection").menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Rename…");
            singleRename.UpdateActionStatus(null); Assert.AreEqual(DropdownMenuAction.Status.Disabled, singleRename.status);
            var menu = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Selection").menu.MenuItems().OfType<DropdownMenuAction>().ToArray();
            Assert.IsFalse(menu.Any(item => item.name == "Batch rename…"));
            ExecuteMenu("Selection", "Text/Replace…");
            ComponentTableOperationWindow dialog = null;
            try
            {
                yield return WaitFor(() => (dialog = Resources.FindObjectsOfTypeAll<ComponentTableOperationWindow>().SingleOrDefault())?.rootVisualElement.Q<TextField>("operationFind") != null);
                dialog.rootVisualElement.Q<TextField>("operationFind").value = "Row";
                dialog.rootVisualElement.Q<TextField>("operationReplacement").value = "Weapon";
                yield return WaitFor(() => dialog.rootVisualElement.Q<Button>("operationApply").enabledSelf);
                CollectionAssert.AreEqual(new[] { "Weapon0 (2)", "Weapon2" }, dialog.rootVisualElement.Q("operationPreviews").Children()
                    .Select(row => row.Query<Label>(className: "acmp-operation-value").ToList().Last().text));
                Table.SetSelection(new[] { Table.itemsSource.IndexOf(assets[3]) });
                Click(dialog.rootVisualElement.Q<Button>("operationApply"));
                yield return WaitFor(() => assets[0].name == "Weapon0 (2)" && assets[2].name == "Weapon2");
                yield return new WaitForSecondsRealtime(.3f);
                Assert.AreEqual("Row3", assets[3].name); Assert.AreEqual("Weapon0", occupied.name);
                CollectionAssert.AreEqual(guids, new[] { assets[0], assets[2] }.Select(asset => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset))));
                Assert.IsFalse(System.IO.File.Exists(folder + "/Row0.asset")); Assert.IsFalse(System.IO.File.Exists(folder + "/Row2.asset"));
                CollectionAssert.AreEqual(assets.Concat(new[] { occupied }), Table.itemsSource);
                CollectionAssert.AreEqual(new[] { assets[3] }, window.GetContext().SelectedAssets);
                Table.ClearSelection();
                foreach (var item in window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Selection").menu.MenuItems().OfType<DropdownMenuAction>()
                    .Where(item => new[] { "Rename…", "Delete assets…", "Text/Replace…", "Text/Trim", "Text/Add prefix and suffix…" }.Contains(item.name)))
                { item.UpdateActionStatus(null); Assert.AreEqual(DropdownMenuAction.Status.Disabled, item.status); }
            }
            finally { if (dialog != null) dialog.Close(); }
        }

        [UnityTest]
        public IEnumerator AssetNames_ContextMenuSupportsAffixesTrimAndExtensions_WithoutEditingComponentText()
        {
            var child = ScriptableObject.CreateInstance<WeaponAsset>(); child.name = " Child ";
            AssetDatabase.AddObjectToAsset(child, assets[1]); AssetDatabase.SaveAssetIfDirty(child); window.Refresh(true);
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Table.SetSelection(new[] { assets[0], assets[2] }.Select(asset => Table.itemsSource.IndexOf(asset)));
            var label = Table.Query<Label>(className: "acmp-table-asset-name").ToList().Single(item => item.userData as Object == assets[0]);
            var menu = AssetMenu(label).MenuItems().OfType<DropdownMenuAction>().ToArray();
            Assert.IsFalse(menu.Any(item => item.name == "Batch rename…"));
            menu.Single(item => item.name == "Text/Add prefix and suffix…").Execute();
            ComponentTableOperationWindow dialog = null;
            try
            {
                yield return WaitFor(() => (dialog = Resources.FindObjectsOfTypeAll<ComponentTableOperationWindow>().SingleOrDefault())?.rootVisualElement.Q<TextField>("operationPrefix") != null);
                dialog.rootVisualElement.Q<TextField>("operationPrefix").value = "cfg_";
                dialog.rootVisualElement.Q<TextField>("operationSuffix").value = "_live";
                yield return WaitFor(() => dialog.rootVisualElement.Q<Button>("operationApply").enabledSelf);
                Click(dialog.rootVisualElement.Q<Button>("operationApply"));
                yield return WaitFor(() => assets[0].name == "cfg_Row0_live" && assets[2].name == "cfg_Row2_live");
                Assert.AreEqual("text_0", Values(0).text); Assert.AreEqual("text_2", Values(2).text);
                using (ComponentsTableExtensions.RegisterCellCommand("Tests/Rename via extension", context =>
                {
                    Assert.IsTrue(context.SelectedCells.All(cell => cell.IsAssetName && cell.ValueType == typeof(string) && cell.PropertyPath == "m_Name"));
                    Assert.IsNull(context.SetSelectedValues(cell => cell.TryGetValue(out var value) ? "ext_" + value : null));
                }, context => context.SelectedCells.All(cell => cell.CanEdit && cell.ValueType == typeof(string))))
                {
                    ExecuteMenu("Selection", "Tests/Rename via extension");
                    yield return WaitFor(() => assets[0].name == "ext_cfg_Row0_live" && assets[2].name == "ext_cfg_Row2_live");
                }
                var childLabel = Table.Query<Label>(className: "acmp-table-asset-name").ToList().Single(item => item.userData as Object == child);
                AssetMenu(childLabel).MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Text/Trim").Execute();
                yield return WaitFor(() => child.name == "Child");
                Assert.AreEqual(folder + "/Row1.asset", AssetDatabase.GetAssetPath(child));
                Assert.AreEqual("Row1", assets[1].name);
                Assert.AreEqual(2, AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(assets[1])).Length);
            }
            finally { if (dialog != null) dialog.Close(); }
        }

        [UnityTest]
        public IEnumerator AssetNames_MenusHideMathIncludingExtensions_WhileNumericCellsKeepIt()
        {
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var calls = 0;
            using (ComponentsTableExtensions.RegisterCellCommand("Math/Name probe", _ => calls++))
            {
                Table.SetSelection(new[] { Table.itemsSource.IndexOf(assets[0]) });
                var actions = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Selection").menu.MenuItems().OfType<DropdownMenuAction>()
                    .Where(item => item.name.StartsWith("Math/", StringComparison.Ordinal)).ToArray();
                Assert.IsNotEmpty(actions);
                foreach (var action in actions) { action.UpdateActionStatus(null); Assert.AreEqual(DropdownMenuAction.Status.Hidden, action.status); }
                actions.Single(item => item.name == "Math/Name probe").Execute(); Assert.AreEqual(0, calls);
                var name = Table.Query<Label>(className: "acmp-table-asset-name").ToList().Single(item => item.userData as Object == assets[0]);
                Assert.IsFalse(AssetMenu(name).MenuItems().OfType<DropdownMenuAction>().Any(item => item.name.StartsWith("Math/", StringComparison.Ordinal)));
                Pick(assets[0], typeof(Cost), "_amount");
                var sum = actions.Single(item => item.name == "Math/Sum");
                sum.UpdateActionStatus(null); Assert.AreEqual(DropdownMenuAction.Status.Normal, sum.status);
                actions.Single(item => item.name == "Math/Name probe").Execute(); Assert.AreEqual(1, calls);
            }
        }

        [UnityTest]
        public IEnumerator DeleteAssets_RequiresConfirmation_IncludesSubAssets_AndCancelDoesNothing()
        {
            var child = ScriptableObject.CreateInstance<WeaponAsset>(); child.name = "Child";
            AssetDatabase.AddObjectToAsset(child, assets[0]); AssetDatabase.SaveAssetIfDirty(child); window.Refresh(true);
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var paths = new[] { assets[0], assets[1] }.Select(AssetDatabase.GetAssetPath).ToArray();
            Table.SetSelection(new[] { assets[0], assets[1] }.Select(asset => Table.itemsSource.IndexOf(asset)));
            ExecuteMenu("Selection", "Delete assets…");
            ComponentTableAssetActionWindow dialog = null;
            try
            {
                yield return WaitFor(() => (dialog = Resources.FindObjectsOfTypeAll<ComponentTableAssetActionWindow>().SingleOrDefault())?.rootVisualElement.Q<ListView>("assetActionPreview") != null);
                Assert.AreEqual(3, dialog.rootVisualElement.Q<ListView>("assetActionPreview").itemsSource.Count);
                Assert.IsTrue(paths.All(path => AssetDatabase.LoadMainAssetAtPath(path) != null));
                Click(dialog.rootVisualElement.Q<Button>("assetActionCancel"));
                yield return null;
                Assert.IsTrue(paths.All(path => AssetDatabase.LoadMainAssetAtPath(path) != null));
                ExecuteMenu("Selection", "Delete assets…");
                yield return WaitFor(() => (dialog = Resources.FindObjectsOfTypeAll<ComponentTableAssetActionWindow>().SingleOrDefault())?.rootVisualElement.Q<Button>("assetActionApply") != null);
                Table.SetSelection(new[] { Table.itemsSource.IndexOf(assets[2]) });
                Click(dialog.rootVisualElement.Q<Button>("assetActionApply"));
                yield return WaitFor(() => paths.All(path => AssetDatabase.LoadMainAssetAtPath(path) == null) && Table.itemsSource.Count == 2);
                Assert.IsTrue(child == null || !AssetDatabase.Contains(child));
                Assert.IsTrue(AssetDatabase.Contains(assets[2])); Assert.IsTrue(AssetDatabase.Contains(assets[3]));
                CollectionAssert.AreEqual(new[] { assets[2] }, window.GetContext().SelectedAssets);
            }
            finally { if (dialog != null) dialog.Close(); }
        }

        [Test]
        public void AssetActions_PreflightStalePreviews_AndNeverDeleteParentForSubAsset()
        {
            var path = AssetDatabase.GetAssetPath(assets[0]); var guid = AssetDatabase.AssetPathToGUID(path);
            var child = ScriptableObject.CreateInstance<WeaponAsset>(); child.name = "Child {index}";
            AssetDatabase.AddObjectToAsset(child, assets[0]); AssetDatabase.SaveAssetIfDirty(child);
            Assert.IsNull(ComponentTableAssetActions.BuildRenamePlan(new Object[] { child }, new[] { "New_Child {index}" }, true, out var subPlan));
            Assert.AreEqual("New_Child {index}", subPlan.Single().After, "Tokens in an asset's original name are literal.");
            Assert.IsNull(ComponentTableAssetActions.ApplyRename(subPlan, out var renamed)); Assert.AreEqual(1, renamed);
            Assert.AreEqual(path, AssetDatabase.GetAssetPath(child)); Assert.AreEqual("Row0", assets[0].name);
            Assert.IsNull(ComponentTableAssetActions.BuildRenamePlan(new Object[] { assets[0], assets[1] }, new[] { "New_Row0", "New_Row1" }, true, out var renamePlan));
            var occupied = ScriptableObject.CreateInstance<WeaponAsset>(); AssetDatabase.CreateAsset(occupied, folder + "/New_Row1.asset");
            Assert.IsNotNull(ComponentTableAssetActions.ApplyRename(renamePlan, out renamed)); Assert.AreEqual(0, renamed);
            Assert.AreEqual("Row0", assets[0].name); Assert.AreEqual("Row1", assets[1].name);
            Assert.IsNotNull(ComponentTableAssetActions.BuildRenamePlan(new Object[] { assets[0] }, new[] { "../Bad" }, false, out _));
            Assert.IsNull(ComponentTableAssetActions.BuildDeletion(new Object[] { assets[0] }, out var stale));
            var sibling = ScriptableObject.CreateInstance<WeaponAsset>(); sibling.name = "Sibling";
            AssetDatabase.AddObjectToAsset(sibling, assets[0]); AssetDatabase.SaveAssetIfDirty(sibling);
            Assert.IsNotNull(ComponentTableAssetActions.Delete(stale, out var deleted)); Assert.AreEqual(0, deleted);
            Assert.IsNull(ComponentTableAssetActions.BuildDeletion(new Object[] { child }, out var plan));
            CollectionAssert.AreEqual(new[] { child }, plan.Affected); Assert.IsEmpty(plan.Files);
            Assert.IsNull(ComponentTableAssetActions.Delete(plan, out deleted)); Assert.AreEqual(1, deleted);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            Assert.AreEqual(guid, AssetDatabase.AssetPathToGUID(path));
            Assert.AreEqual(2, AssetDatabase.LoadAllAssetsAtPath(path).Length);
            Assert.IsTrue(AssetDatabase.Contains(assets[0])); Assert.IsTrue(AssetDatabase.Contains(sibling));
        }

        [UnityTest]
        public IEnumerator DuplicateSelectedAssets_PreservesPendingValuesAndReferences_AndUsesUniquePaths()
        {
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var source = ScriptableObject.CreateInstance<ComponentsAsset>(); source.Container.Add<Cost>().Amount = 91;
            AssetDatabase.CreateAsset(source, folder + "/Shared.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[2] }, "_componentsContainer", typeof(Cost), source, true, true);
            assets[0].ComponentsContainer.TryGet(out Cost originalCost); originalCost.Amount = 65;
            assets[0].ComponentsContainer.TryGet(out TableCellValues originalValues); originalValues.asset = assets[3];
            EditorUtility.SetDirty(assets[0]);
            window.Refresh(true);
            Table.SetSelection(new[] { 0, 2 });
            ExecuteMenu("Selection", "Duplicate assets");
            yield return WaitFor(() => Table.itemsSource.Count == 6 && window.GetContext().SelectedAssets.Count == 2);
            var copies = window.GetContext().SelectedAssets.Cast<WeaponAsset>().ToArray();
            Assert.IsTrue(copies.All(copy => !assets.Contains(copy)));
            var local = copies.Single(copy => copy.ComponentsContainer.Entries.OfType<Cost>().Single().Amount == 65);
            local.ComponentsContainer.TryGet(out TableCellValues values); Assert.AreSame(assets[3], values.asset);
            Assert.AreNotSame(originalValues, values);
            var shared = copies.Single(copy => copy != local);
            using (var serialized = new SerializedObject(shared))
            {
                var reference = ComponentEditorOperations.Find(serialized.FindProperty("_componentsContainer"), typeof(Cost)).managedReferenceValue as SharedComponentReference;
                Assert.IsNotNull(reference); Assert.AreSame(source, reference.Source);
            }
            foreach (var copy in copies)
            {
                var path = AssetDatabase.GetAssetPath(copy);
                Assert.AreEqual(folder, System.IO.Path.GetDirectoryName(path).Replace('\\', '/'));
                Assert.AreEqual(System.IO.Path.GetFileNameWithoutExtension(path), copy.name);
                Assert.IsFalse(assets.Any(original => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(original)) == AssetDatabase.AssetPathToGUID(path)));
            }
            var paths = copies.Select(AssetDatabase.GetAssetPath).ToArray();
            Table.SetSelection(new[] { assets[0], assets[2] }.Select(asset => Table.itemsSource.IndexOf(asset)));
            ExecuteMenu("Selection", "Duplicate assets");
            yield return WaitFor(() => Table.itemsSource.Count == 8);
            Assert.IsFalse(window.GetContext().SelectedAssets.Any(copy => paths.Contains(AssetDatabase.GetAssetPath(copy))));
            Assert.AreEqual(65, originalCost.Amount);
            Table.ClearSelection();
            var action = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Selection").menu.MenuItems()
                .OfType<DropdownMenuAction>().Single(item => item.name == "Duplicate assets");
            action.UpdateActionStatus(null); Assert.AreEqual(DropdownMenuAction.Status.Disabled, action.status);
            action.Execute(); Assert.AreEqual(8, Table.itemsSource.Count);
        }

        [UnityTest]
        public IEnumerator DuplicateAssetContextMenu_CopiesClickedSubAssetOrSelectedRows()
        {
            var child = ScriptableObject.CreateInstance<WeaponAsset>(); child.name = "Child"; child.ComponentsContainer.Add<Cost>().Amount = 77;
            AssetDatabase.AddObjectToAsset(child, assets[1]); AssetDatabase.SaveAssetIfDirty(child);
            window.Refresh(true);
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Table.SetSelection(new[] { assets[0], assets[2] }.Select(asset => Table.itemsSource.IndexOf(asset)));
            var name = Table.Query<Label>(className: "acmp-table-asset-name").ToList().Single(label => label.userData as Object == child);
            AssetMenu(name).MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Duplicate assets").Execute();
            yield return WaitFor(() => Table.itemsSource.Count == 6 && window.GetContext().SelectedAssets.Count == 1);
            var copy = (WeaponAsset)window.GetContext().SelectedAssets.Single();
            Assert.AreNotSame(child, copy); Assert.IsTrue(AssetDatabase.IsMainAsset(copy));
            Assert.AreEqual(folder + "/Child.asset", AssetDatabase.GetAssetPath(copy));
            copy.ComponentsContainer.TryGet(out Cost cost); Assert.AreEqual(77, cost.Amount);
            Assert.AreEqual(2, AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(assets[1])).Length);
            Table.SetSelection(new[] { assets[0], assets[2] }.Select(asset => Table.itemsSource.IndexOf(asset)));
            yield return WaitFor(() => window.rootVisualElement.Q("pinnedAssetNames").Query<Label>().ToList().Any(label => label.text == assets[0].name));
            var pinned = window.rootVisualElement.Q("pinnedAssetNames").Query<Label>().ToList().Single(label => label.text == assets[0].name);
            AssetMenu(pinned).MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Duplicate assets").Execute();
            yield return WaitFor(() => Table.itemsSource.Count == 8 && window.GetContext().SelectedAssets.Count == 2);
            Assert.IsTrue(window.GetContext().SelectedAssets.All(selected => !assets.Contains(selected) && selected != child && selected != copy));
        }

        [UnityTest]
        public IEnumerator AssetContextMenu_SingleRowSelectionOpensClickedAsset()
        {
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Table.SetSelection(new[] { 0 });
            var previousSelection = Selection.objects;
            Selection.objects = new Object[] { assets[0], assets[1] };
            var before = Resources.FindObjectsOfTypeAll<ComponentAssetInspectorWindow>();
            try
            {
                var name = Table.Query<Label>(className: "acmp-table-asset-name").ToList().Single(label => label.userData as Object == assets[2]);
                var action = AssetMenu(name).MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Open in New Inspector");
                action.UpdateActionStatus(null);
                Assert.AreEqual(DropdownMenuAction.Status.Normal, action.status);
                action.Execute();
                yield return null; yield return null;
                var first = Resources.FindObjectsOfTypeAll<ComponentAssetInspectorWindow>().Single(inspector => !before.Contains(inspector));
                CollectionAssert.AreEqual(new[] { assets[2] }, first.Targets);
                CollectionAssert.AreEqual(new[] { assets[0], assets[1] }, Selection.objects);
                CollectionAssert.AreEqual(new[] { assets[0] }, Table.selectedItems);
                Selection.activeObject = assets[3];
                yield return WaitFor(() => first.Editors.Any(editor => editor.target == assets[2]));
                Assert.IsFalse(first.Editors.Any(editor => editor.target == assets[3]));
                action.Execute(); yield return null;
                Assert.AreEqual(2, Resources.FindObjectsOfTypeAll<ComponentAssetInspectorWindow>().Count(inspector => !before.Contains(inspector)),
                    "Each invocation opens a fresh Inspector window.");
                Table.Q<ScrollView>().horizontalScroller.value = 450;
                yield return WaitFor(() => !window.rootVisualElement.Q("pinnedAssetNames").ClassListContains("acmp-hidden"));
                yield return null; yield return null;
                var pinnedName = window.rootVisualElement.Q("pinnedAssetNames").Query<Label>().ToList().Single(label => label.text == assets[3].name);
                AssetMenu(pinnedName).MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Open in New Inspector").Execute();
                yield return null;
                Assert.IsTrue(Resources.FindObjectsOfTypeAll<ComponentAssetInspectorWindow>()
                    .Any(inspector => !before.Contains(inspector) && inspector.Targets.SequenceEqual(new[] { assets[3] })));
                var disabled = new DropdownMenu(); window.BuildAssetMenu(disabled, null);
                var unavailable = disabled.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Open in New Inspector"); unavailable.UpdateActionStatus(null);
                Assert.AreEqual(DropdownMenuAction.Status.Disabled, unavailable.status);
            }
            finally
            {
                foreach (var inspector in Resources.FindObjectsOfTypeAll<ComponentAssetInspectorWindow>().Where(inspector => !before.Contains(inspector))) inspector.Close();
                Selection.objects = previousSelection;
            }
        }

        [UnityTest]
        public IEnumerator AssetContextMenu_SelectedRowsOpenLockedMultiSelectionInspector() => ExerciseAssetInspectorSelection(false);

        [UnityTest]
        public IEnumerator AssetContextMenu_PinnedSelectedRowsOpenLockedMultiSelectionInspector() => ExerciseAssetInspectorSelection(true);

        private IEnumerator ExerciseAssetInspectorSelection(bool pinned)
        {
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Table.SetSelection(new[] { 0, 2 });
            if (pinned)
            {
                Table.Q<ScrollView>().horizontalScroller.value = 450;
                yield return WaitFor(() => !window.rootVisualElement.Q("pinnedAssetNames").ClassListContains("acmp-hidden"));
                yield return null; yield return null;
            }
            var name = pinned ? window.rootVisualElement.Q("pinnedAssetNames").Query<Label>().ToList().Single(label => label.text == assets[0].name)
                : Table.Query<Label>(className: "acmp-table-asset-name").ToList().Single(label => label.userData as Object == assets[1]);
            var previousSelection = Selection.objects;
            Selection.activeObject = assets[3];
            var before = Resources.FindObjectsOfTypeAll<ComponentAssetInspectorWindow>();
            try
            {
                AssetMenu(name).MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Open in New Inspector").Execute();
                yield return null; yield return null;
                var inspector = Resources.FindObjectsOfTypeAll<ComponentAssetInspectorWindow>().Single(created => !before.Contains(created));
                var expected = new[] { assets[0], assets[2] };
                yield return WaitFor(() => inspector.Editors.Any(editor => editor.targets.Length == 2 && expected.All(asset => editor.targets.Contains(asset))));
                CollectionAssert.AreEqual(expected, inspector.Targets);
                CollectionAssert.AreEqual(expected, Table.selectedItems);
                Assert.AreSame(assets[3], Selection.activeObject, "The Inspector leaves the Project selection unchanged.");
                Table.SetSelection(new[] { 1, 3 });
                Selection.activeObject = assets[1];
                yield return null; yield return null;
                Assert.IsTrue(inspector.Editors.Any(editor => editor.targets.Length == 2 && expected.All(asset => editor.targets.Contains(asset))),
                    "The new Inspector stays locked to the original multi-selection.");
            }
            finally
            {
                foreach (var inspector in Resources.FindObjectsOfTypeAll<ComponentAssetInspectorWindow>().Where(created => !before.Contains(created))) inspector.Close();
                Selection.objects = previousSelection;
            }
        }

        private static DropdownMenu AssetMenu(Label label)
        {
            var menu = new DropdownMenu();
            using (var trigger = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 1, mousePosition = label.worldBound.center }))
            using (var populate = ContextualMenuPopulateEvent.GetPooled(trigger, menu, label, null))
            {
                populate.PreventDefault();
                label.SendEvent(populate);
            }
            return menu;
        }

        [UnityTest]
        public IEnumerator TsvImport_ClipboardUsesGuidAcrossReorderedHiddenRowsAndColumns_WithUndo()
        {
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var textTitle = Table.columns.First(column => column.name == typeof(TableCellValues).FullName + ":text").title;
            var costTitle = Table.columns.First(column => column.name == typeof(Cost).FullName + ":_amount").title;
            var enabledTitle = Table.columns.First(column => column.name == typeof(TableCellValues).FullName + ":enabled").title;
            var weightTitle = Table.columns.First(column => column.name == typeof(TableCellValues).FullName + ":weight").title;
            var guids = assets.Select(asset => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset))).ToArray();
            var originalRows = Table.itemsSource.Cast<Object>().ToArray();
            window.rootVisualElement.Q<ToolbarSearchField>("assetFilter").value = folder + " Row1";
            yield return WaitFor(() => Table.itemsSource.Count == 1);
            Table.columns.First(column => column.name == typeof(Cost).FullName + ":_amount").visible = false;
            Table.SetSelection(new[] { 0 });
            var message = "  Русский\ttext\n\"quoted\"  ";
            EditorGUIUtility.systemCopyBuffer = string.Join("\r\n", new[]
            {
                "GUID\t" + textTitle + "\t" + costTitle + "\t" + enabledTitle + "\t" + weightTitle,
                guids[2] + "\tsecond\t88\tFALSE\t2.5",
                guids[0] + "\t\"" + message.Replace("\"", "\"\"") + "\"\t77.00\tTRUE\t1,25",
                new string('0', 32) + "\toutside\t5\tFALSE\t0"
            }) + "\r\n";
            ExecuteMenu("File", "Import TSV from clipboard");
            yield return WaitFor(() => Cost(0) == 77 && Cost(2) == 88);
            Assert.AreEqual(message, Values(0).text); Assert.IsTrue(Values(0).enabled);
            Assert.AreEqual(1.25f, Values(0).weight); Assert.AreEqual(2.5f, Values(2).weight);
            Assert.AreEqual(11, Cost(1)); Assert.AreEqual(13, Cost(3));
            CollectionAssert.AreEqual(new[] { assets[1] }, window.GetContext().SelectedAssets);
            StringAssert.Contains("1 rows outside", window.rootVisualElement.Q<HelpBox>("clipboardFeedback").text);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            yield return WaitFor(() => Cost(0) == 10 && Cost(2) == 12);
            Assert.AreEqual("text_0", Values(0).text); Assert.IsFalse(Values(0).enabled);
            window.rootVisualElement.Q<ToolbarSearchField>("assetFilter").value = folder;
            yield return WaitFor(() => Table.itemsSource.Count == 4);
            CollectionAssert.AreEqual(originalRows, Table.itemsSource);
        }

        [UnityTest]
        public IEnumerator TsvImport_ValidatesTheWholeDocumentBeforeChangingAnyAsset()
        {
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var guids = assets.Select(asset => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset))).ToArray();
            var costTitle = Table.columns.First(column => column.name == typeof(Cost).FullName + ":_amount").title;
            window.ImportTsv("GUID\t" + costTitle + "\n" + guids[0] + "\t50\n" + guids[1] + "\tinvalid");
            Assert.AreEqual(10, Cost(0)); Assert.AreEqual(11, Cost(1));
            StringAssert.Contains("No changes were applied", window.rootVisualElement.Q<HelpBox>("clipboardFeedback").text);
            var limited = Table.columns.First(column => column.name == typeof(TableCellValues).FullName + ":limited").title;
            window.ImportTsv("GUID\t" + limited + "\n" + guids[0] + "\t3\n" + guids[1] + "\t99");
            Assert.AreEqual(2, Values(0).limited); Assert.AreEqual(2, Values(1).limited);
            var source = ScriptableObject.CreateInstance<ComponentsAsset>(); source.Container.Add<Cost>().Amount = 29;
            AssetDatabase.CreateAsset(source, folder + "/Shared import.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[1] }, "_componentsContainer", typeof(Cost), source, true, true);
            window.ImportTsv("GUID\t" + costTitle + "\n" + guids[0] + "\t50\n" + guids[1] + "\tignore shared");
            Assert.AreEqual(50, Cost(0)); Assert.AreEqual(29, Cost(1));
            Assert.AreEqual(29, source.Container.Items.OfType<Cost>().Single().Amount);
            StringAssert.Contains("1 shared, missing or unsupported cells ignored", window.rootVisualElement.Q<HelpBox>("clipboardFeedback").text);
            window.ImportTsv("GUID\t" + costTitle + "\n" + guids[0] + "\t50\n" + guids[0] + "\t51");
            Assert.AreEqual(50, Cost(0));
            StringAssert.Contains("more than once", window.rootVisualElement.Q<HelpBox>("clipboardFeedback").text);
            window.ImportTsv("Asset\t" + costTitle + "\nRow0\t50");
            Assert.AreEqual(50, Cost(0));
            StringAssert.Contains("requires a GUID", window.rootVisualElement.Q<HelpBox>("clipboardFeedback").text);
        }

        [UnityTest]
        public IEnumerator TsvFiles_RoundTripUnicodeQuotesAndReferenceGuids_IgnoresComplexValues()
        {
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var columns = new[] { "text", "tint", "asset", "weight" }.Select(path => typeof(TableCellValues).FullName + ":" + path).ToArray();
            foreach (var column in Table.columns) column.visible = column.name == "asset" || columns.Contains(column.name);
            var message = "Текст\t\"quotes\"\nNext line";
            var color = new Color(0.25f, 0.5f, 0.75f, 0.5f);
            Values(0).text = message; Values(0).tint = color; Values(0).asset = assets[1]; Values(0).weight = 1.25f;
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AnvelopTsv_" + Guid.NewGuid().ToString("N") + ".tsv");
            try
            {
                window.ExportRows(false, true, path);
                var text = System.IO.File.ReadAllText(path);
                var data = ComponentsTableWindow.ParseCells(text);
                Assert.AreEqual("GUID", data[0][0]); Assert.AreEqual(5, data.Count);
                Assert.AreEqual(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(assets[0])), data[1][0]);
                Assert.AreEqual(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(assets[1])),
                    data[1][data[0].IndexOf(Table.columns.First(column => column.name == columns[2]).title)]);
                var colorIndex = data[0].IndexOf(Table.columns.First(column => column.name == columns[1]).title);
                Assert.AreEqual("", data[1][colorIndex]);
                Values(0).text = "Changed"; Values(0).tint = Color.blue; Values(0).asset = null; Values(0).weight = 10;
                window.ImportTsvFile(path);
                yield return WaitFor(() => Values(0).text == message && Values(0).asset == assets[1]);
                Assert.AreEqual(Color.blue, Values(0).tint); Assert.AreEqual(1.25f, Values(0).weight);
                var title = Table.columns.First(column => column.name == columns[1]).title;
                window.ImportTsv("GUID\t" + title + "\n" + data[1][0] + "\tignore this value");
                Assert.AreEqual(Color.blue, Values(0).tint);
                StringAssert.Contains("1 shared, missing or unsupported cells ignored", window.rootVisualElement.Q<HelpBox>("clipboardFeedback").text);
            }
            finally { if (System.IO.File.Exists(path)) System.IO.File.Delete(path); }
        }

        [UnityTest]
        public IEnumerator TsvReferences_UseOnlyGuidsForPrefabsTexturesAndSprites_AndIgnoreClassInstances()
        {
            var probe = assets[0].ComponentsContainer.Add<TableTsvProbe>();
            var gameObject = new GameObject("TSV prefab");
            try { probe.prefab = PrefabUtility.SaveAsPrefabAsset(gameObject, folder + "/Reference.prefab"); }
            finally { Object.DestroyImmediate(gameObject); }
            var texture = new Texture2D(2, 2);
            var imagePath = folder + "/Reference.png";
            try { System.IO.File.WriteAllBytes(imagePath, texture.EncodeToPNG()); }
            finally { Object.DestroyImmediate(texture); }
            AssetDatabase.ImportAsset(imagePath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(imagePath);
            importer.textureType = TextureImporterType.Sprite; importer.SaveAndReimport();
            probe.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(imagePath);
            probe.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(imagePath);
            Assert.IsNotNull(probe.sprite);
            window.Refresh(true);
            var prefix = typeof(TableTsvProbe).FullName + ":";
            yield return WaitFor(() => Table.columns.Any(column => column.name == prefix + "prefab"));
            foreach (var column in Table.columns) column.visible = column.name == "asset" || column.name.StartsWith(prefix);
            window.ExportRows(false);
            var data = ComponentsTableWindow.ParseCells(EditorGUIUtility.systemCopyBuffer);
            string Title(string field) => Table.columns.First(column => column.name == prefix + field).title;
            var row = data[1];
            Assert.AreEqual(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(probe.prefab)), row[data[0].IndexOf(Title("prefab"))]);
            Assert.AreEqual(AssetDatabase.AssetPathToGUID(imagePath), row[data[0].IndexOf(Title("texture"))]);
            Assert.AreEqual(AssetDatabase.AssetPathToGUID(imagePath), row[data[0].IndexOf(Title("sprite"))]);
            Assert.AreEqual("", row[data[0].IndexOf(Title("instance"))]);
            row[data[0].IndexOf(Title("instance"))] = "ignore this class instance";
            var prefab = probe.prefab; var sprite = probe.sprite;
            probe.prefab = null; probe.texture = null; probe.sprite = null;
            probe.mode = TableTsvMode.Default; probe.mask = 0; probe.letter = 'a';
            window.ImportTsv(string.Join("\t", data[0]) + "\n" + string.Join("\t", row));
            StringAssert.StartsWith("Imported TSV:", window.rootVisualElement.Q<HelpBox>("clipboardFeedback").text);
            assets[0].ComponentsContainer.TryGet(out probe);
            Assert.AreSame(prefab, probe.prefab); Assert.AreSame(sprite, probe.sprite); Assert.IsNotNull(probe.texture);
            Assert.AreEqual(7, probe.instance.number);
            Assert.AreEqual(TableTsvMode.Mode2, probe.mode); Assert.AreEqual(5, probe.mask.value); Assert.AreEqual('я', probe.letter);
            var guid = data[1][0];
            var cost = typeof(Cost).FullName + ":_amount";
            window.ImportTsv("GUID\t" + cost + "\t" + Title("texture") + "\n" + guid + "\t99\t" + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(prefab)));
            Assert.AreEqual(10, Cost(0)); Assert.IsNotNull(probe.texture);
            StringAssert.Contains("does not match the field type", window.rootVisualElement.Q<HelpBox>("clipboardFeedback").text);
        }

        [UnityTest]
        public IEnumerator TsvSubAssets_RequireLocalIdsInsteadOfEditingTheWrongGuidMatch()
        {
            var child = ScriptableObject.CreateInstance<WeaponAsset>(); child.name = "Child"; child.ComponentsContainer.Add<Cost>().Amount = 43;
            AssetDatabase.AddObjectToAsset(child, assets[0]); AssetDatabase.SaveAssetIfDirty(child);
            window.Refresh(true);
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var cost = typeof(Cost).FullName + ":_amount";
            foreach (var column in Table.columns) column.visible = column.name == "asset" || column.name == cost;
            window.ExportRows(false);
            var data = ComponentsTableWindow.ParseCells(EditorGUIUtility.systemCopyBuffer);
            CollectionAssert.AreEqual(new[] { "GUID", "Asset", "Local ID", "Cost · Amount" }, data[0]);
            var row = data.Skip(1).Single(line => line[1] == "Child");
            Assert.AreEqual(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(assets[0])), row[0]);
            StringAssert.StartsWith("id:", row[2]); row[3] = "65";
            window.ImportTsv(string.Join("\t", data[0]) + "\n" + string.Join("\t", row));
            Assert.AreEqual(65, child.ComponentsContainer.Entries.OfType<Cost>().Single().Amount); Assert.AreEqual(10, Cost(0));
            window.ImportTsv("GUID\tCost · Amount\n" + row[0] + "\t90");
            Assert.AreEqual(65, child.ComponentsContainer.Entries.OfType<Cost>().Single().Amount); Assert.AreEqual(10, Cost(0));
            StringAssert.Contains("multiple subassets", window.rootVisualElement.Q<HelpBox>("clipboardFeedback").text);
        }

        [UnityTest]
        public IEnumerator Requirements_MarkMissingCellsInNativeView() => ExerciseRequirements(false);

        [UnityTest]
        public IEnumerator Requirements_MarkMissingCellsInSimpleView() => ExerciseRequirements(true);

        private IEnumerator ExerciseRequirements(bool simple)
        {
            var parent = Requirements("Parent", null, typeof(Ammo));
            var profile = Requirements("Child", parent, typeof(Cost));
            assets[1].ComponentsContainer.Remove<Cost>();
            assets[2].ComponentsContainer.Remove<TempTitleLocalization>();
            var source = ScriptableObject.CreateInstance<ComponentsAsset>(); source.Container.Add<Cost>();
            AssetDatabase.CreateAsset(source, folder + "/Shared.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[3] }, "_componentsContainer", typeof(Cost), source, true, true);
            window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = simple;
            window.Refresh(true);
            Columns(typeof(Cost).FullName + ":_amount", typeof(Ammo).FullName + ":", typeof(TempTitleLocalization).FullName + ":_value");
            yield return Ready(assets[1], typeof(Cost), "_amount");
            Assert.IsTrue(Cell(assets[1], typeof(Cost), "_amount").ClassListContains("acmp-table-required-missing"));
            Assert.AreEqual("＋ Add required", Cell(assets[1], typeof(Cost), "_amount").Q<Button>("missingComponentAction").text);
            Assert.Greater(Cell(assets[1], typeof(Cost), "_amount").resolvedStyle.borderLeftWidth, 0);
            Assert.IsFalse(Cell(assets[0], typeof(Cost), "_amount").ClassListContains("acmp-table-required-missing"));
            Assert.IsFalse(Cell(assets[3], typeof(Cost), "_amount").ClassListContains("acmp-table-required-missing"), "A valid shared component satisfies requirements.");
            foreach (var asset in assets)
                Assert.IsTrue(Cell(asset, typeof(Ammo), "").ClassListContains("acmp-table-required-missing"), "Inherited required types must get columns even when absent from every asset.");
            Assert.IsFalse(Cell(assets[2], typeof(TempTitleLocalization), "_value").ClassListContains("acmp-table-required-missing"), "Optional missing components must not be marked required.");
            source.Container.Remove<Cost>(); EditorUtility.SetDirty(source); window.Refresh(false);
            yield return WaitFor(() => Cell(assets[3], typeof(Cost), "_amount")?.Q<Button>("missingComponentAction")?.text == "Repair required…");
            Assert.IsTrue(Cell(assets[3], typeof(Cost), "_amount").ClassListContains("acmp-table-required-missing"));
            using (var serialized = new SerializedObject(profile))
            {
                serialized.FindProperty("_requiredTypes").arraySize = 0;
                serialized.FindProperty("_parent").objectReferenceValue = null;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            window.Refresh(false);
            yield return WaitFor(() => !Cell(assets[1], typeof(Cost), "_amount").ClassListContains("acmp-table-required-missing"));
            Assert.AreEqual("＋ Add component", Cell(assets[1], typeof(Cost), "_amount").Q<Button>("missingComponentAction").text);
        }

        [UnityTest]
        public IEnumerator Requirements_FilterMenuPreservesQuery_AndRepairUndoUpdatesRows()
        {
            Requirements("RequiredCost", null, typeof(Cost));
            assets[1].ComponentsContainer.Remove<Cost>();
            var source = ScriptableObject.CreateInstance<ComponentsAsset>();
            AssetDatabase.CreateAsset(source, folder + "/Broken.asset");
            source.Container.Add<Cost>();
            ComponentEditorOperations.FromAsset(new Object[] { assets[3] }, "_componentsContainer", typeof(Cost), source, true, true);
            source.Container.Remove<Cost>(); EditorUtility.SetDirty(source);
            window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = true;
            window.Refresh(true); Columns(typeof(Cost).FullName + ":_amount");
            var search = window.rootVisualElement.Q<ToolbarSearchField>("assetFilter");
            ExecuteMenu("Validation", "Show rows with missing required components");
            Assert.AreEqual(folder + " is:missing", search.value);
            CollectionAssert.AreEqual(new[] { assets[1], assets[3] }, window.GetContext().VisibleAssets);
            var menuAction = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Validation").menu.MenuItems()
                .OfType<DropdownMenuAction>().Single(action => action.name == "Show rows with missing required components");
            menuAction.UpdateActionStatus(null);
            Assert.AreEqual(DropdownMenuAction.Status.Normal, menuAction.status);
            yield return Ready(assets[1], typeof(Cost), "_amount");
            Click(Cell(assets[1], typeof(Cost), "_amount").Q<Button>("missingComponentAction"));
            yield return WaitFor(() => window.GetContext().VisibleAssets.Count == 1);
            Assert.AreSame(assets[3], window.GetContext().VisibleAssets[0]);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            yield return WaitFor(() => window.GetContext().VisibleAssets.Count == 2);
            ExecuteMenu("Validation", "Show rows with missing required components");
            Assert.AreEqual(folder + " is:missing", search.value, "Repeating the command keeps the filter without adding duplicates.");
            CollectionAssert.AreEqual(new[] { assets[1], assets[3] }, window.GetContext().VisibleAssets);
            search.value = folder;
            Assert.AreEqual(folder, search.value);
            CollectionAssert.AreEqual(assets, window.GetContext().VisibleAssets);
            search.value = folder + " IS:MISSING cost.amount > 0";
            Assert.IsEmpty(window.GetContext().VisibleAssets, "Keyword and value comparisons must both match.");
            search.value = folder + " IS:MISSING Row1";
            CollectionAssert.AreEqual(new[] { assets[1] }, window.GetContext().VisibleAssets);
        }

        [Test]
        public void Requirements_FilterKeywordDoesNotConsumeLiteralValues_AndCompletionReplacesWholeKeyword()
        {
            Assert.IsFalse(ComponentTableFilter.HasMissingRequiredFilter("text = is:missing"));
            Assert.IsFalse(ComponentTableFilter.HasMissingRequiredFilter("text ~ \"value is:missing here\""));
            Assert.IsFalse(ComponentTableFilter.HasMissingRequiredFilter("is:missing-more"));
            Assert.IsTrue(ComponentTableFilter.HasMissingRequiredFilter("Row IS:MISSING text = is:missing"));
            Assert.AreEqual("is:missing text = is:missing IS:MISSING", ComponentTableFilter.AddMissingRequiredFilter("is:missing text = is:missing IS:MISSING"));
            Assert.AreEqual("text = is:missing is:missing", ComponentTableFilter.AddMissingRequiredFilter("text = is:missing"));
            var suggestion = ComponentTableFilterCompletion.Suggest("Row is:", 7, Array.Empty<ComponentTableCell>());
            CollectionAssert.Contains(suggestion.Items, "is:missing");
            Assert.AreEqual(4, suggestion.Start); Assert.AreEqual(7, suggestion.End);
        }

        [UnityTest]
        public IEnumerator Requirements_AddAllMissingUsesDefaultsPreservesValuesAndLinks_AndUndoRedoRestoresRows()
        {
            var parent = Requirements("Parent", null, typeof(Ammo));
            Requirements("Child", parent, typeof(Cost), typeof(Ammo));
            assets[1].ComponentsContainer.Remove<Cost>();
            assets[1].ComponentsContainer.Remove<TempTitleLocalization>();
            var source = ScriptableObject.CreateInstance<ComponentsAsset>(); source.Container.Add<Cost>().Amount = 55;
            AssetDatabase.CreateAsset(source, folder + "/Valid.asset");
            var broken = ScriptableObject.CreateInstance<ComponentsAsset>(); broken.Container.Add<Cost>();
            AssetDatabase.CreateAsset(broken, folder + "/Broken.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[2] }, "_componentsContainer", typeof(Cost), source, true, true);
            ComponentEditorOperations.FromAsset(new Object[] { assets[3] }, "_componentsContainer", typeof(Cost), broken, true, true);
            broken.Container.Remove<Cost>(); EditorUtility.SetDirty(broken);
            var preset = ScriptableObject.CreateInstance<ComponentsAsset>();
            preset.Container.Add<Cost>().Amount = 73; preset.Container.Add<Ammo>().Amount = 9;
            AssetDatabase.CreateAsset(preset, folder + "/Defaults.asset");
            var previousDefaults = ComponentDefaults.instance.Preset;
            try
            {
                ComponentDefaults.instance.SetPreset(preset);
                window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = true;
                window.Refresh(true);
                var search = window.rootVisualElement.Q<ToolbarSearchField>("assetFilter");
                search.value = folder + " is:missing";
                yield return WaitFor(() => window.GetContext().VisibleAssets.Count == 4);
                Table.SetSelection(new[] { 0 }); // Visible-rows command must not be limited to selection.
                Undo.FlushUndoRecordObjects();
                ExecuteMenu("Validation", "Add missing required components to visible rows");
                yield return WaitFor(() => window.GetContext().VisibleAssets.Count == 0);
                Assert.AreEqual(10, Cost(0)); Assert.AreEqual(73, Cost(1));
                Assert.AreEqual(55, Cost(2)); Assert.AreEqual(73, Cost(3));
                foreach (var asset in assets)
                {
                    Assert.IsTrue(asset.ComponentsContainer.TryGet(out Ammo ammo)); Assert.AreEqual(9, ammo.Amount);
                    Assert.AreEqual(asset == assets[1] ? 3 : 4, asset.ComponentsContainer.Count, "No duplicate inherited requirements or broken-link entries.");
                }
                Assert.IsFalse(assets[1].ComponentsContainer.Has<TempTitleLocalization>(), "Optional missing components stay missing.");
                Assert.IsTrue(assets[2].ComponentsContainer.TryGet(out Cost sharedCost));
                Assert.AreSame(source.Container.FindLocal(typeof(Cost)), sharedCost);
                Assert.AreEqual(55, ((Cost)source.Container.FindLocal(typeof(Cost))).Amount);
                Assert.IsFalse(broken.Container.Has<Cost>(), "Repairing a link must not modify its source.");
                using (var serialized = new SerializedObject(assets[2]))
                    Assert.IsInstanceOf<SharedComponentReference>(ComponentEditorOperations.Find(serialized.FindProperty("_componentsContainer"), typeof(Cost)).managedReferenceValue);
                using (var serialized = new SerializedObject(assets[3]))
                    Assert.IsInstanceOf<Cost>(ComponentEditorOperations.Find(serialized.FindProperty("_componentsContainer"), typeof(Cost)).managedReferenceValue);
                var action = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Validation").menu.MenuItems()
                    .OfType<DropdownMenuAction>().Single(item => item.name == "Add missing required components to visible rows");
                yield return WaitFor(() => { action.UpdateActionStatus(null); return action.status == DropdownMenuAction.Status.Disabled; });
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                yield return WaitFor(() => window.GetContext().VisibleAssets.Count == 4);
                Assert.IsTrue(assets.All(asset => !asset.ComponentsContainer.Has<Ammo>()), "One Undo restores every row and component type.");
                Assert.IsFalse(assets[1].ComponentsContainer.Has<Cost>()); Assert.IsFalse(assets[3].ComponentsContainer.Has<Cost>());
                using (var serialized = new SerializedObject(assets[3]))
                {
                    var reference = (SharedComponentReference)ComponentEditorOperations.Find(serialized.FindProperty("_componentsContainer"), typeof(Cost)).managedReferenceValue;
                    Assert.AreSame(broken, reference.Source);
                }
                Assert.AreEqual(10, Cost(0)); Assert.AreEqual(55, Cost(2));
                Undo.PerformRedo();
                yield return WaitFor(() => window.GetContext().VisibleAssets.Count == 0);
                Assert.IsTrue(assets.All(asset => asset.ComponentsContainer.Has<Ammo>()));
                Assert.AreEqual(73, Cost(1)); Assert.AreEqual(73, Cost(3));
            }
            finally { ComponentDefaults.instance.SetPreset(previousDefaults); }
        }

        [UnityTest]
        public IEnumerator Requirements_AddMissingToVisibleRowsRespectsFilter()
        {
            Requirements("RequiredCost", null, typeof(Cost));
            assets[1].ComponentsContainer.Remove<Cost>(); assets[3].ComponentsContainer.Remove<Cost>();
            window.Refresh(true);
            window.rootVisualElement.Q<ToolbarSearchField>("assetFilter").value = folder + " Row1 is:missing";
            yield return WaitFor(() => window.GetContext().VisibleAssets.Count == 1);
            ExecuteMenu("Validation", "Add missing required components to visible rows");
            yield return WaitFor(() => window.GetContext().VisibleAssets.Count == 0);
            Assert.IsTrue(assets[1].ComponentsContainer.Has<Cost>());
            Assert.IsFalse(assets[3].ComponentsContainer.Has<Cost>(), "Hidden assets must remain unchanged.");
            Assert.AreEqual(10, Cost(0)); Assert.AreEqual(12, Cost(2));
        }

        [UnityTest]
        public IEnumerator Requirements_AddMissingToSelectedAssetsSkipsOtherRowsAndReadOnlyAssets()
        {
            Requirements("RequiredAmmo", null, typeof(Ammo));
            window.Refresh(true);
            yield return WaitFor(() => window.GetContext().VisibleAssets.Count == 4);
            var action = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Validation").menu.MenuItems()
                .OfType<DropdownMenuAction>().Single(item => item.name == "Add missing required components to selected assets");
            Table.ClearSelection(); action.UpdateActionStatus(null);
            Assert.AreEqual(DropdownMenuAction.Status.Disabled, action.status);
            var previousFlags = assets[3].hideFlags;
            try
            {
                assets[3].hideFlags |= HideFlags.NotEditable;
                Table.SetSelection(new[] { 3 }); action.UpdateActionStatus(null);
                Assert.AreEqual(DropdownMenuAction.Status.Disabled, action.status);
                Table.SetSelection(new[] { 1, 2, 3 }); action.UpdateActionStatus(null);
                Assert.AreEqual(DropdownMenuAction.Status.Normal, action.status);
                action.Execute();
                yield return WaitFor(() => assets[1].ComponentsContainer.Has<Ammo>() && assets[2].ComponentsContainer.Has<Ammo>());
                Assert.IsFalse(assets[0].ComponentsContainer.Has<Ammo>(), "Unselected assets stay unchanged.");
                Assert.IsFalse(assets[3].ComponentsContainer.Has<Ammo>(), "Read-only assets stay unchanged.");
                yield return WaitFor(() => { action.UpdateActionStatus(null); return action.status == DropdownMenuAction.Status.Disabled; });
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                yield return WaitFor(() => assets.All(asset => !asset.ComponentsContainer.Has<Ammo>()));
            }
            finally { assets[3].hideFlags = previousFlags; }
        }

        private ComponentRequirementsProfile Requirements(string name, ComponentRequirementsProfile parent, params Type[] types)
        {
            var profile = ScriptableObject.CreateInstance<ComponentRequirementsProfile>();
            using (var serialized = new SerializedObject(profile))
            {
                serialized.FindProperty("_assetScript").objectReferenceValue = name == "Parent" ? null : MonoScript.FromScriptableObject(assets[0]);
                serialized.FindProperty("_containerPath").stringValue = "_componentsContainer";
                serialized.FindProperty("_parent").objectReferenceValue = parent;
                var required = serialized.FindProperty("_requiredTypes"); required.arraySize = types.Length;
                for (var index = 0; index < types.Length; index++) required.GetArrayElementAtIndex(index).stringValue = types[index].AssemblyQualifiedName;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.CreateAsset(profile, folder + "/" + name + ".asset");
            return profile;
        }

        [UnityTest]
        public IEnumerator AssetRows_DragSelectsRangesAndKeepsModifierClicks() => ExerciseRowDragging(false);

        [UnityTest]
        public IEnumerator AssetRows_PinnedDragSelectsRangesAndKeepsModifierClicks() => ExerciseRowDragging(true);

        private IEnumerator ExerciseRowDragging(bool pinned)
        {
            window.position = new Rect(40, 40, 900, 500);
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Table.Q<ScrollView>().horizontalScroller.value = pinned ? 450 : 0;
            yield return null; yield return null;
            Func<int, Label> name = index => (pinned ? window.rootVisualElement.Q("pinnedAssetNames") : (VisualElement)Table)
                .Query<Label>(className: pinned ? "acmp-pinned-name" : "acmp-table-asset-name").ToList().Single(label => label.text == assets[index].name);
            RowPointer(name(1), EventType.MouseDown, name(1).worldBound.center);
            RowPointer(name(3), EventType.MouseDrag, name(3).worldBound.center);
            yield return null;
            CollectionAssert.AreEqual(new[] { assets[1], assets[2], assets[3] }, Table.selectedItems);
            RowPointer(window.rootVisualElement, EventType.MouseDrag, name(2).worldBound.center);
            yield return null;
            CollectionAssert.AreEqual(new[] { assets[1], assets[2] }, Table.selectedItems, "Dragging back shrinks the range.");
            RowPointer(window.rootVisualElement, EventType.MouseUp, name(2).worldBound.center);
            yield return null;
            CollectionAssert.AreEqual(new[] { assets[1], assets[2] }, Table.selectedItems, "Release must not collapse the dragged range.");
            Assert.IsFalse(window.rootVisualElement.HasPointerCapture(PointerId.mousePointerId));
            Assert.IsEmpty(window.GetContext().SelectedCells);
            RowPointer(name(0), EventType.MouseDown, name(0).worldBound.center);
            RowPointer(name(0), EventType.MouseUp, name(0).worldBound.center);
            yield return null;
            CollectionAssert.AreEqual(new[] { assets[0] }, Table.selectedItems);
            RowPointer(name(2), EventType.MouseDown, name(2).worldBound.center, EventModifiers.Shift);
            RowPointer(name(2), EventType.MouseUp, name(2).worldBound.center, EventModifiers.Shift);
            yield return null;
            CollectionAssert.AreEquivalent(new[] { assets[0], assets[1], assets[2] }, Table.selectedItems);
            var additive = Application.platform == RuntimePlatform.OSXEditor ? EventModifiers.Command : EventModifiers.Control;
            RowPointer(name(3), EventType.MouseDown, name(3).worldBound.center, additive);
            RowPointer(name(3), EventType.MouseUp, name(3).worldBound.center, additive);
            yield return null;
            CollectionAssert.AreEquivalent(assets, Table.selectedItems);
            RowPointer(name(0), EventType.MouseDown, name(0).worldBound.center);
            RowPointer(name(0), EventType.MouseUp, name(0).worldBound.center);
            RowPointer(name(2), EventType.MouseDown, name(2).worldBound.center, additive);
            RowPointer(window.rootVisualElement, EventType.MouseDrag, name(3).worldBound.center, additive);
            RowPointer(window.rootVisualElement, EventType.MouseUp, name(3).worldBound.center, additive);
            yield return null;
            CollectionAssert.AreEqual(new[] { assets[0], assets[2], assets[3] }, Table.selectedItems, "Ctrl/Cmd-drag adds the range to existing rows.");
        }

        [UnityTest]
        public IEnumerator AssetRows_DragScrollsAndStopsAfterRelease()
        {
            window.position = new Rect(40, 40, 900, 500);
            window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = true;
            assets = assets.Concat(Enumerable.Range(assets.Length, 16).Select(index =>
            {
                var asset = ScriptableObject.CreateInstance<WeaponAsset>();
                asset.ComponentsContainer.Add<Cost>().Amount = index;
                AssetDatabase.CreateAsset(asset, folder + "/Row" + index + ".asset");
                return asset;
            })).ToArray();
            window.Refresh(true);
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var scroll = Table.Q<ScrollView>();
            yield return WaitFor(() => scroll.verticalScroller.highValue > 0);
            yield return null; yield return null;
            var first = Table.Query<Label>(className: "acmp-table-asset-name").ToList().Single(label => label.text == assets[0].name);
            var edge = new Vector2(first.worldBound.center.x, scroll.contentViewport.worldBound.yMax - 2);
            RowPointer(first, EventType.MouseDown, first.worldBound.center);
            RowPointer(window.rootVisualElement, EventType.MouseDrag, edge);
            yield return WaitFor(() => scroll.verticalScroller.value > 0 && Table.selectedItems.Cast<Object>().Contains(assets.Last()));
            RowPointer(window.rootVisualElement, EventType.MouseUp, edge);
            CollectionAssert.AreEqual(assets, Table.selectedItems);
            Assert.IsFalse(window.rootVisualElement.HasPointerCapture(PointerId.mousePointerId));
            scroll.verticalScroller.value = 0;
            var until = EditorApplication.timeSinceStartup + 0.15;
            while (EditorApplication.timeSinceStartup < until) yield return null;
            Assert.AreEqual(0, scroll.verticalScroller.value, "Autoscroll must stop on release.");
        }

        private static void RowPointer(VisualElement target, EventType type, Vector2 position, EventModifiers modifiers = EventModifiers.None)
        {
            var raw = new Event { type = type, button = 0, mousePosition = position, modifiers = modifiers };
            if (type == EventType.MouseDown) { using (var evt = PointerDownEvent.GetPooled(raw)) target.SendEvent(evt); }
            else if (type == EventType.MouseUp) { using (var evt = PointerUpEvent.GetPooled(raw)) target.SendEvent(evt); }
            else { using (var evt = PointerMoveEvent.GetPooled(raw)) target.SendEvent(evt); }
        }

        [UnityTest]
        public IEnumerator PinnedNames_FollowRowsAndAllowSelectionAfterHorizontalScrolling()
        {
            window.position = new Rect(40, 40, 900, 500);
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var scroll = Table.Q<ScrollView>();
            var names = window.rootVisualElement.Q("pinnedAssetNames");
            scroll.horizontalScroller.value = 450;
            yield return WaitFor(() => !names.ClassListContains("acmp-hidden") && names.worldBound.width > 0);
            yield return null; yield return null;
            var pinned = names.Query<Label>().ToList().Single(label => label.text == assets[2].name);
            Assert.AreEqual(scroll.contentViewport.worldBound.xMin, pinned.worldBound.xMin, 1);
            var original = Table.Query<Label>(className: "acmp-table-asset-name").ToList().Single(label => label.text == assets[2].name);
            Assert.AreEqual(original.worldBound.yMin, pinned.worldBound.yMin, 1);
            using (var evt = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = pinned.worldBound.center })) pinned.SendEvent(evt);
            using (var evt = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = pinned.worldBound.center })) pinned.SendEvent(evt);
            CollectionAssert.AreEquivalent(new[] { assets[2] }, Table.selectedItems);
            Assert.IsTrue(pinned.ClassListContains("acmp-pinned-name-selected"));
            var additive = Application.platform == RuntimePlatform.OSXEditor ? EventModifiers.Command : EventModifiers.Control;
            var last = names.Query<Label>().ToList().Single(label => label.text == assets[3].name);
            using (var evt = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, modifiers = additive, mousePosition = last.worldBound.center })) last.SendEvent(evt);
            using (var evt = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, modifiers = additive, mousePosition = last.worldBound.center })) last.SendEvent(evt);
            CollectionAssert.AreEquivalent(new[] { assets[2], assets[3] }, Table.selectedItems);
            Table.fixedItemHeight = 160; Table.Rebuild();
            yield return WaitFor(() => scroll.verticalScroller.highValue > 100);
            scroll.verticalScroller.value = 100;
            yield return null; yield return null;
            foreach (var label in names.Query<Label>().ToList().Where(label => !label.ClassListContains("acmp-hidden")))
            {
                var native = Table.Query<Label>(className: "acmp-table-asset-name").ToList().Single(item => item.text == label.text);
                Assert.AreEqual(native.worldBound.yMin, label.worldBound.yMin, 1);
            }
            window.rootVisualElement.Q<ToolbarSearchField>("assetFilter").value = folder + " Row2";
            yield return WaitFor(() => Table.itemsSource.Count == 1);
            yield return null; yield return null;
            CollectionAssert.AreEqual(new[] { assets[2].name }, names.Query<Label>().ToList().Where(label => !label.ClassListContains("acmp-hidden")).Select(label => label.text));
            Click(window.rootVisualElement.Q(className: "acmp-pinned-header").Q<Button>("pin:asset"));
            yield return WaitFor(() => names.ClassListContains("acmp-hidden"));
        }

        [UnityTest]
        public IEnumerator PinnedField_RemainsEditableAndAlignedAfterScrollResizeAndUnpin()
        {
            window.position = new Rect(40, 40, 900, 500);
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var key = typeof(Cost).FullName + ":_amount";
            Click(Table.Q<Button>("pin:" + key));
            yield return WaitFor(() => window.rootVisualElement.Q("pinned:" + key) != null);
            var scroll = Table.Q<ScrollView>();
            scroll.horizontalScroller.value = 500;
            var pinned = window.rootVisualElement.Q("pinned:" + key);
            yield return WaitFor(() => !pinned.ClassListContains("acmp-hidden") && pinned.worldBound.width > 0);
            yield return null; yield return null;
            Assert.AreEqual(window.rootVisualElement.Q("pinnedAssetNames").worldBound.xMax, pinned.worldBound.xMin, 1);
            var copy = pinned.Q<IntegerField>();
            var ownerIndex = Array.FindIndex(assets, asset => { asset.ComponentsContainer.TryGet(out Cost cost); return cost.Amount == copy.value; });
            using (var evt = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = copy.worldBound.center })) copy.SendEvent(evt);
            using (var evt = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = copy.worldBound.center })) copy.SendEvent(evt);
            yield return WaitFor(() => Details.Q<IntegerField>() != null);
            yield return TypeValue(Details.Q<IntegerField>(), "67");
            Click(Details.Q<Button>("applyCellValue"));
            yield return WaitFor(() => Cost(ownerIndex) == 67 && copy.value == 67);
            var resize = window.rootVisualElement.Q("resize:" + key);
            var start = resize.worldBound.center;
            using (var evt = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = start })) resize.SendEvent(evt);
            using (var evt = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, button = 0, mousePosition = start + new Vector2(40, 0) })) resize.SendEvent(evt);
            using (var evt = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = start + new Vector2(40, 0) })) resize.SendEvent(evt);
            yield return WaitFor(() => Mathf.Abs(pinned.worldBound.width - 250) < 1);
            var pin = window.rootVisualElement.Query<Button>("pin:" + key).ToList().Last();
            yield return null; yield return null;
            yield return WaitFor(() => pin.panel.Pick(pin.worldBound.center) == pin);
            Click(pin);
            yield return WaitFor(() => window.rootVisualElement.Q("pinned:" + key) == null);
            Assert.AreEqual(67, Cost(ownerIndex));
        }

        [UnityTest]
        public IEnumerator MultiplePins_PreserveVisualNavigationAndInlineEditingAfterRebuild()
        {
            Columns(typeof(Cost).FullName + ":_amount", typeof(TableCellValues).FullName + ":amount", typeof(TableCellValues).FullName + ":weight", typeof(TableCellValues).FullName + ":text");
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var amount = typeof(TableCellValues).FullName + ":amount";
            var weight = typeof(TableCellValues).FullName + ":weight";
            Click(Table.Q<Button>("pin:" + amount));
            yield return WaitFor(() => window.rootVisualElement.Q("pinned:" + amount) != null);
            Click(Table.Q<Button>("pin:" + weight));
            yield return WaitFor(() => window.rootVisualElement.Q("pinned:" + weight) != null);
            window.CreateGUI();
            yield return null; yield return null;
            var scroll = Table.Q<ScrollView>(); scroll.horizontalScroller.value = 600;
            var pinned = window.rootVisualElement.Q("pinned:" + amount);
            yield return WaitFor(() => pinned != null && !pinned.ClassListContains("acmp-hidden"));
            yield return null; yield return null;
            var next = window.rootVisualElement.Q("pinned:" + weight);
            Assert.AreEqual(pinned.worldBound.xMax, next.worldBound.xMin, 1);
            var cell = pinned.Q("cell:" + assets[0].EditorId() + ":" + amount);
            yield return WaitFor(() => cell.worldBound.height > 0 && cell.Contains(cell.panel.Pick(cell.worldBound.center)));
            using (var evt = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = cell.worldBound.center })) cell.SendEvent(evt);
            using (var evt = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = cell.worldBound.center })) cell.SendEvent(evt);
            Key(Table, KeyCode.RightArrow, '\0');
            Assert.IsTrue(next.Q("cell:" + assets[0].EditorId() + ":" + weight).ClassListContains("acmp-table-cell-selected"));
            Key(Table, KeyCode.LeftArrow, '\0');
            Key(Table, KeyCode.F2, '\0');
            yield return null; yield return null;
            yield return TypeValue(cell.Q<IntegerField>(), "82", false);
            yield return WaitFor(() => Values(0).amount == 82);
            Assert.AreEqual(101, Values(1).amount);
            window.rootVisualElement.Q<ToolbarSearchField>("assetFilter").value = folder + " Row1";
            yield return WaitFor(() => Table.itemsSource.Count == 1);
            yield return null; yield return null;
            Assert.AreEqual(1, pinned.Query<IntegerField>().ToList().Count);
            Assert.AreEqual(101, pinned.Q<IntegerField>().value);
        }

        [UnityTest]
        public IEnumerator CompactToolbar_InspectorTogglePersistsAcrossRebuild()
        {
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Assert.IsTrue(Details.ClassListContains("acmp-hidden"));
            Assert.IsNull(window.rootVisualElement.Q("tableHint"));
            var toggle = window.rootVisualElement.Q<Button>("showInspector");
            Click(toggle);
            yield return null;
            Assert.IsTrue(toggle.ClassListContains("acmp-inspector-open"));
            window.CreateGUI();
            yield return Ready(assets[0], typeof(Cost), "_amount");
            toggle = window.rootVisualElement.Q<Button>("showInspector");
            Assert.IsTrue(toggle.ClassListContains("acmp-inspector-open"));
            Click(toggle);
            yield return null;
            Assert.IsFalse(toggle.ClassListContains("acmp-inspector-open"));
        }

        [UnityTest]
        public IEnumerator AssetSelection_EscapeWorksFromToolbarAndBothHeadersSelectFilteredRows()
        {
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var menu = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Selection");
            menu.menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "All assets").Execute();
            Assert.AreEqual(4, Table.selectedItems.Count());
            Key(menu, KeyCode.Escape, '\0');
            Assert.IsEmpty(Table.selectedItems);
            var header = Table.Q("header:asset");
            using (var evt = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = header.worldBound.center })) header.SendEvent(evt);
            using (var evt = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = header.worldBound.center })) header.SendEvent(evt);
            Assert.AreEqual(4, Table.selectedItems.Count());
            Key(Table, KeyCode.Escape, '\0');
            Assert.IsEmpty(Table.selectedItems);
            window.rootVisualElement.Q<ToolbarSearchField>("assetFilter").value = folder + " Row1";
            Table.Q<ScrollView>().horizontalScroller.value = 400;
            yield return null; yield return null;
            header = window.rootVisualElement.Q(className: "acmp-pinned-header").Q("header:asset");
            using (var evt = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = header.worldBound.center })) header.SendEvent(evt);
            using (var evt = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = header.worldBound.center })) header.SendEvent(evt);
            CollectionAssert.AreEqual(new[] { assets[1] }, Table.selectedItems);
        }

        [UnityTest]
        public IEnumerator PinnedPresentation_KeepsHeaderTextRowInsetsAndColors()
        {
            window.position = new Rect(40, 40, 900, 500);
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var key = typeof(Cost).FullName + ":_amount";
            Click(Table.Q<Button>("pin:" + key));
            yield return WaitFor(() => window.rootVisualElement.Q("pinned:" + key) != null);
            yield return Ready(assets[1], typeof(Cost), "_amount");
            var nativeHeader = Table.Q("header:asset");
            var sourceTitle = nativeHeader.Q<Label>();
            var headerY = sourceTitle.worldBound.y;
            var titleInset = sourceTitle.worldBound.x - nativeHeader.worldBound.x;
            var original = Table.Query<Label>(className: "acmp-table-asset-name").ToList().First(label => label.text == assets[1].name);
            var sourceColumn = Table.Query<VisualElement>(className: "unity-multi-column-header__column").ToList().Single(header => header.name == "asset");
            var textInset = original.worldBound.x - sourceColumn.worldBound.x + original.resolvedStyle.paddingLeft;
            Table.Q<ScrollView>().horizontalScroller.value = 400;
            yield return null; yield return null; yield return null;
            var fixedHeader = window.rootVisualElement.Q(className: "acmp-pinned-header").Q("header:asset");
            Assert.AreEqual(headerY, fixedHeader.Q<Label>().worldBound.y, .5f);
            Assert.AreEqual(titleInset, fixedHeader.Q<Label>().worldBound.x - fixedHeader.worldBound.x, .5f);
            var pinned = window.rootVisualElement.Q("pinnedAssetNames").Query<Label>().ToList().First(label => label.text == original.text);
            Assert.AreEqual(textInset, pinned.resolvedStyle.paddingLeft, .5f);
            Assert.AreEqual(original.resolvedStyle.backgroundColor, pinned.resolvedStyle.backgroundColor);
            var source = Cell(assets[1], typeof(Cost), "_amount");
            var copy = window.rootVisualElement.Q("pinned:" + key).Q(source.name);
            Assert.AreEqual(source.resolvedStyle.backgroundColor, copy.resolvedStyle.backgroundColor);
            Assert.AreEqual(source.resolvedStyle.paddingLeft, copy.resolvedStyle.paddingLeft);
            Pick(assets[0], typeof(Cost), "_amount");
            Key(Table, KeyCode.C, '\0', EventModifiers.Control);
            yield return null; yield return null;
            var feedback = window.rootVisualElement.Q<HelpBox>("clipboardFeedback");
            Assert.IsNotNull(feedback);
            Assert.AreEqual(DisplayStyle.None, feedback.Q(className: "unity-help-box__icon").resolvedStyle.display);
            Assert.AreEqual(0, feedback.resolvedStyle.backgroundColor.a);
        }

        [UnityTest]
        public IEnumerator HorizontalWheel_ScrollsCellsAndHeadersWithoutEditingValues()
        {
            window.position = new Rect(80, 80, 800, 400);
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var scroll = Table.Q<ScrollView>();
            yield return WaitFor(() => scroll.horizontalScroller.highValue > 100);
            var field = Cell(assets[0], typeof(Cost), "_amount").Q<IntegerField>();
            void Wheel(VisualElement target, Vector2 delta, EventModifiers modifiers = EventModifiers.None)
            {
                using (var evt = WheelEvent.GetPooled(new Event
                    { type = EventType.ScrollWheel, delta = delta, modifiers = modifiers, mousePosition = target.worldBound.center }))
                    target.SendEvent(evt);
            }
            var y = scroll.scrollOffset.y;
            Wheel(field, new Vector2(0, 3), EventModifiers.Shift);
            Assert.Greater(scroll.scrollOffset.x, 0, "Shift + wheel over an input must scroll horizontally.");
            Assert.AreEqual(y, scroll.scrollOffset.y);
            Assert.AreEqual(10, Cost(0), "Scrolling over a number field must not change its value.");
            scroll.horizontalScroller.value = 0;
            Wheel(field, new Vector2(3, 0));
            Assert.Greater(scroll.scrollOffset.x, 0, "Horizontal trackpad delta must be preserved even without vertical overflow.");
            var x = scroll.scrollOffset.x;
            Wheel(window.rootVisualElement.Q("componentGroups"), new Vector2(0, 3), EventModifiers.Shift);
            Assert.Greater(scroll.scrollOffset.x, x, "Component group headers must also support scrolling.");
            Wheel(Table.Q<VisualElement>("header:" + typeof(Cost).FullName + ":_amount"), new Vector2(-3, 0));
            Assert.AreEqual(x, scroll.scrollOffset.x, 0.1f);
            Wheel(field, new Vector2(-10000, 0));
            Assert.AreEqual(0, scroll.scrollOffset.x);
            Wheel(field, new Vector2(10000, 0));
            Assert.AreEqual(scroll.horizontalScroller.highValue, scroll.scrollOffset.x);
            scroll.horizontalScroller.value = 0;
            Table.fixedItemHeight = 160;
            Table.Rebuild();
            yield return WaitFor(() => scroll.verticalScroller.highValue > 100);
            Wheel(scroll.contentViewport, new Vector2(0, 3));
            Assert.Greater(scroll.scrollOffset.y, 0, "Ordinary wheel must still scroll rows vertically.");
            Assert.AreEqual(0, scroll.scrollOffset.x);
        }

        [UnityTest]
        public IEnumerator ArbitraryIntegerCells_ApplyOnlySelectedFieldsAndUndoAsOneAction()
        {
            Columns(typeof(Cost).FullName + ":_amount", typeof(TableCellValues).FullName + ":amount");
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Pick(assets[0], typeof(Cost), "_amount");
            Pick(assets[2], typeof(Cost), "_amount", EventModifiers.Control);
            Pick(assets[0], typeof(TableCellValues), "amount", EventModifiers.Command);
            yield return WaitFor(() => Details.Q<IntegerField>() != null);
            Assert.AreEqual(3, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            yield return TypeValue(Details.Q<IntegerField>(), "44");
            Click(Details.Q<Button>("applyCellValue"));
            yield return WaitFor(() => Cost(0) == 44 && Cost(2) == 44 && Values(0).amount == 44);
            Assert.AreEqual(11, Cost(1)); Assert.AreEqual(102, Values(2).amount);
            Assert.AreEqual("key_0", assets[0].ComponentsContainer.Entries.OfType<TempTitleLocalization>().Single().Value);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            yield return WaitFor(() => Cost(0) == 10 && Cost(2) == 12 && Values(0).amount == 100);
            Undo.PerformRedo();
            yield return WaitFor(() => Cost(0) == 44 && Values(0).amount == 44);
        }

        [UnityTest]
        public IEnumerator StringsAcrossColumnsAndIncompatibleSelection_AreHandledExplicitly()
        {
            Columns(typeof(TempTitleLocalization).FullName + ":_value", typeof(TableCellValues).FullName + ":text", typeof(Cost).FullName + ":_amount");
            var titleColumn = Table.columns.First(column => column.name.StartsWith(typeof(TempTitleLocalization).FullName + ":"));
            titleColumn.visible = true;
            var titlePath = titleColumn.name.Substring((typeof(TempTitleLocalization).FullName + ":").Length);
            yield return Ready(assets[0], typeof(TempTitleLocalization), titlePath);
            Pick(assets[0], typeof(TempTitleLocalization), titlePath);
            Assert.AreEqual(1, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count, "First string cell should be selected.");
            Pick(assets[1], typeof(TableCellValues), "text", EventModifiers.Control);
            Assert.AreEqual(2, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count, "Both string cells should remain selected.");
            yield return WaitFor(() => Details.Q<TextField>() != null);
            yield return TypeText(Details.Q<TextField>(), "shared_text");
            Click(Details.Q<Button>("applyCellValue"));
            yield return WaitFor(() => Values(1).text == "shared_text");
            Assert.AreEqual("shared_text", assets[0].ComponentsContainer.Entries.OfType<TempTitleLocalization>().Single().Value);
            Assert.AreEqual("text_0", Values(0).text);
            Pick(assets[2], typeof(Cost), "_amount", EventModifiers.Control);
            Assert.IsNull(Details.Q<Button>("applyCellValue"));
            StringAssert.Contains("same type", Details.Q<HelpBox>().text);
            Assert.AreEqual(12, Cost(2));
        }

        [UnityTest]
        public IEnumerator RangeColumnAndFiltering_PreserveOnlyVisibleCellSelection()
        {
            Columns(typeof(Cost).FullName + ":_amount");
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Pick(assets[0], typeof(Cost), "_amount");
            Pick(assets[3], typeof(Cost), "_amount", EventModifiers.Shift);
            Assert.AreEqual(4, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            Pick(assets[1], typeof(Cost), "_amount", EventModifiers.Control);
            Assert.AreEqual(3, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            ExecuteMenu("Selection", "Select column");
            Assert.AreEqual(4, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            window.rootVisualElement.Q<ToolbarSearchField>("assetFilter").value = folder + " Row2";
            yield return WaitFor(() => Table.itemsSource.Count == 1 && Details.Q<IntegerField>() != null);
            yield return TypeValue(Details.Q<IntegerField>(), "61");
            Click(Details.Q<Button>("applyCellValue"));
            yield return WaitFor(() => Cost(2) == 61);
            Assert.AreEqual(10, Cost(0)); Assert.AreEqual(11, Cost(1)); Assert.AreEqual(13, Cost(3));
            window.CreateGUI();
            yield return WaitFor(() => Details.Q<Button>("applyCellValue") != null);
            Assert.IsNull(window.rootVisualElement.Q<Toggle>("selectCellsMode"));
            Assert.IsNull(window.rootVisualElement.Q<Button>("clearCells"));
            Assert.AreEqual("· 1 cell selected", window.rootVisualElement.Q("tableStatusBar").Q<Label>("selectedCellCount").text);
            ExecuteMenu("Selection", "Clear cells");
            Assert.AreEqual("· 0 cells selected", window.rootVisualElement.Q("tableStatusBar").Q<Label>("selectedCellCount").text);
            Assert.IsNull(Details.Q<Button>("applyCellValue"));
            window.Close(); window = null;
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<ComponentEditBuffer>());
        }

        [UnityTest]
        public IEnumerator SharedCells_CanBeSelectedForCopyButCannotBeWrittenThrough()
        {
            var source = ScriptableObject.CreateInstance<ComponentsAsset>(); source.Container.Add<Cost>().Amount = 90;
            AssetDatabase.CreateAsset(source, folder + "/Shared.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[1] }, "_componentsContainer", typeof(Cost), source, true, true);
            window.Refresh(true); Columns(typeof(Cost).FullName + ":_amount");
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Pick(assets[0], typeof(Cost), "_amount");
            Pick(assets[1], typeof(Cost), "_amount", EventModifiers.Control);
            Assert.AreEqual(2, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            Assert.IsNull(Details.Q<Button>("applyCellValue"), "Shared selection must not enable bulk writes.");
            EditorGUIUtility.systemCopyBuffer = "keep clipboard";
            Key(Table, KeyCode.C, '\0', EventModifiers.Command);
            Assert.AreEqual("keep clipboard", EditorGUIUtility.systemCopyBuffer, "A mixed block must not silently discard shared references.");
            ExecuteMenu("Selection", "Select column");
            Assert.AreEqual(4, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            Pick(assets[1], typeof(Cost), "_amount", EventModifiers.Control);
            Assert.AreEqual(3, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            yield return WaitFor(() => Details.Q<IntegerField>() != null);
            yield return TypeValue(Details.Q<IntegerField>(), "29");
            Click(Details.Q<Button>("applyCellValue"));
            yield return WaitFor(() => Cost(0) == 29 && Cost(2) == 29 && Cost(3) == 29);
            Assert.AreEqual(90, Cost(1));
            Assert.AreEqual(90, ((Cost)source.Container.FindLocal(typeof(Cost))).Amount);
        }

        [Test]
        public void Apply_PreflightsConstraintsAndStaleLinksBeforeAnyWrites()
        {
            var a = new ComponentTableCell(assets[0], typeof(TableCellValues), "amount");
            var b = new ComponentTableCell(assets[1], typeof(TableCellValues), "limited");
            var buffer = ScriptableObject.CreateInstance<ComponentEditBuffer>();
            buffer.value = new TableCellValues { amount = 8 };
            try
            {
                using (var serialized = new SerializedObject(buffer))
                {
                    var value = serialized.FindProperty("value.amount");
                    Assert.IsNotNull(ComponentTableCells.Apply(new[] { a, b }, "_componentsContainer", a, value));
                    Assert.AreEqual(100, Values(0).amount); Assert.AreEqual(2, Values(1).limited);
                    value.intValue = 4;
                    Assert.IsNull(ComponentTableCells.Apply(new[] { a, b }, "_componentsContainer", a, value));
                    Assert.AreEqual(4, Values(0).amount); Assert.AreEqual(4, Values(1).limited);
                    assets[1].ComponentsContainer.Remove<TableCellValues>();
                    value.intValue = 3;
                    Assert.IsNotNull(ComponentTableCells.Apply(new[] { a, b }, "_componentsContainer", a, value));
                    Assert.AreEqual(4, Values(0).amount);
                }
            }
            finally { buffer.value = null; Object.DestroyImmediate(buffer); }
        }

        [UnityTest]
        public IEnumerator RectangleCopyPaste_UsesVisibleColumnsAndOneUndo()
        {
            Columns(typeof(Cost).FullName + ":_amount", typeof(TableCellValues).FullName + ":amount");
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Pick(assets[0], typeof(Cost), "_amount");
            Pick(assets[1], typeof(TableCellValues), "amount", EventModifiers.Shift);
            Assert.AreEqual(4, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            Key(Table, KeyCode.C, '\0', EventModifiers.Command);
            Assert.AreEqual("10\t100\n11\t101", EditorGUIUtility.systemCopyBuffer);
            Pick(assets[2], typeof(Cost), "_amount");
            Key(Table, KeyCode.V, '\0', EventModifiers.Command);
            yield return WaitFor(() => Cost(2) == 10 && Values(2).amount == 100 && Cost(3) == 11 && Values(3).amount == 101);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            yield return WaitFor(() => Cost(2) == 12 && Values(2).amount == 102 && Cost(3) == 13);
            Pick(assets[0], typeof(Cost), "_amount");
            EditorGUIUtility.systemCopyBuffer = "99\tinvalid";
            Key(Table, KeyCode.V, '\0', EventModifiers.Command);
            Assert.AreEqual(10, Cost(0)); Assert.AreEqual(100, Values(0).amount);
            StringAssert.Contains("No changes", window.rootVisualElement.Q<HelpBox>("clipboardFeedback").text);
        }

        [UnityTest]
        public IEnumerator NavigationAndHeaderSelection_WorkWithoutSelectionMode()
        {
            Columns(typeof(Cost).FullName + ":_amount", typeof(TableCellValues).FullName + ":amount");
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Pick(assets[0], typeof(Cost), "_amount");
            Key(Table, KeyCode.RightArrow, '\0');
            Assert.IsTrue(Cell(assets[0], typeof(TableCellValues), "amount").ClassListContains("acmp-table-cell-selected"));
            Key(Table, KeyCode.DownArrow, '\0', EventModifiers.Shift);
            Assert.AreEqual(2, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            Key(Table, KeyCode.F2, '\0');
            yield return null; yield return null;
            yield return WaitFor(() => Cell(assets[1], typeof(TableCellValues), "amount").Q<IntegerField>()?.worldBound.width > 0);
            yield return new WaitForSecondsRealtime(.1f);
            yield return TypeValue(Cell(assets[1], typeof(TableCellValues), "amount").Q<IntegerField>(), "77", false);
            yield return WaitFor(() => Values(1).amount == 77);
            Assert.AreEqual(100, Values(0).amount);
        }

        [UnityTest]
        public IEnumerator DragHeaderAndMissingComponent_WorkInTheGrid()
        {
            Columns(typeof(Cost).FullName + ":_amount", typeof(TableCellValues).FullName + ":amount");
            yield return Ready(assets[0], typeof(Cost), "_amount");
            var first = Cell(assets[0], typeof(Cost), "_amount");
            var last = Cell(assets[1], typeof(TableCellValues), "amount");
            using (var evt = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = first.worldBound.center })) first.SendEvent(evt);
            using (var evt = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, button = 0, mousePosition = last.worldBound.center })) last.SendEvent(evt);
            using (var evt = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = last.worldBound.center })) last.SendEvent(evt);
            Assert.AreEqual(4, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            var header = Table.Q("header:" + typeof(Cost).FullName + ":_amount");
            using (var evt = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = header.worldBound.center })) header.SendEvent(evt);
            using (var evt = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = header.worldBound.center })) header.SendEvent(evt);
            Assert.AreEqual(4, Table.Query<VisualElement>(className: "acmp-table-cell-selected").ToList().Count);
            Assert.IsTrue(Cell(assets[3], typeof(Cost), "_amount").ClassListContains("acmp-table-cell-selected"));
            assets[2].ComponentsContainer.Remove<Cost>(); EditorUtility.SetDirty(assets[2]); window.Refresh(false);
            yield return null; yield return null;
            yield return WaitFor(() => Cell(assets[2], typeof(Cost), "_amount")?.Q<Button>()?.worldBound.width > 0);
            Click(Cell(assets[2], typeof(Cost), "_amount").Q<Button>());
            yield return WaitFor(() => assets[2].ComponentsContainer.Entries.OfType<Cost>().Any());
            Assert.IsFalse(Table.columns.First(column => column.name.EndsWith(":text")).visible, "Structural refresh preserves hidden columns.");
        }

        [UnityTest]
        public IEnumerator NativeFieldsAndSharedClipboard_KeepPresentationAndReferenceChoices()
        {
            Columns(typeof(TableCellValues).FullName + ":tint", typeof(TableCellValues).FullName + ":asset", typeof(Cost).FullName + ":_amount");
            yield return Ready(assets[0], typeof(TableCellValues), "tint");
            Assert.IsNotNull(Cell(assets[0], typeof(TableCellValues), "tint").Q<ColorField>());
            Assert.AreEqual(Color.red, Cell(assets[0], typeof(TableCellValues), "tint").Q<ColorField>().value);
            Assert.IsNotNull(Cell(assets[0], typeof(TableCellValues), "asset").Q<ObjectField>());
            var source = ScriptableObject.CreateInstance<ComponentsAsset>(); source.Container.Add<Cost>().Amount = 90;
            AssetDatabase.CreateAsset(source, folder + "/Shared.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[0] }, "_componentsContainer", typeof(Cost), source, true, true);
            window.Refresh(false);
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Assert.IsFalse(Cell(assets[0], typeof(Cost), "_amount").Q<IntegerField>().enabledInHierarchy);
            Pick(assets[0], typeof(Cost), "_amount");
            Key(Table, KeyCode.C, '\0', EventModifiers.Command);
            Assert.IsTrue(ComponentTableClipboard.Decode(EditorGUIUtility.systemCopyBuffer).shared);
            var copyMenu = new DropdownMenu(); window.BuildCellMenu(copyMenu, new ComponentTableCell(assets[0], typeof(Cost), "_amount"));
            copyMenu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Copy/Field values").Execute();
            Assert.AreEqual("90", EditorGUIUtility.systemCopyBuffer);
            Key(Table, KeyCode.C, '\0', EventModifiers.Command | EventModifiers.Shift);
            Assert.IsTrue(ComponentTableClipboard.Decode(EditorGUIUtility.systemCopyBuffer).shared);
            Pick(assets[2], typeof(Cost), "_amount");
            Key(Table, KeyCode.F2, '\0');
            yield return new WaitForSecondsRealtime(.1f);
            Key(Table, KeyCode.V, '\0', EventModifiers.Command);
            yield return WaitFor(() => IsShared(assets[2]));
            Assert.AreSame(source, ComponentTableClipboard.Source(new ComponentTableCell(assets[2], typeof(Cost), "_amount"), "_componentsContainer"));
            var local = new ComponentTableCell(assets[3], typeof(Cost), "_amount");
            var menu = new DropdownMenu(); window.BuildCellMenu(menu, local);
            menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Paste/Whole component as local copy").Execute();
            Assert.IsFalse(IsShared(assets[3])); Assert.AreEqual(90, Cost(3));
            using (var serialized = new SerializedObject(source))
            {
                ComponentEditorOperations.Find(serialized.FindProperty("_componentsContainer"), typeof(Cost)).FindPropertyRelative("_amount").intValue = 110;
                serialized.ApplyModifiedProperties();
            }
            Assert.AreEqual(110, Cost(2)); Assert.AreEqual(90, Cost(3));
            var shared = new ComponentTableCell(assets[2], typeof(Cost), "_amount");
            menu = new DropdownMenu(); window.BuildCellMenu(menu, shared);
            menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "Sharing/Make local copy").Execute();
            Assert.IsFalse(IsShared(assets[2])); Assert.AreEqual(110, Cost(2));
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            yield return WaitFor(() => IsShared(assets[2]));
        }

        [Test]
        public void ComponentClipboard_PreservesSnapshotAndRejectsSelfReferencesAtomically()
        {
            var source = ScriptableObject.CreateInstance<ComponentsAsset>(); source.Container.Add<Cost>().Amount = 70;
            AssetDatabase.CreateAsset(source, folder + "/ClipboardSource.asset");
            var payload = ComponentTableClipboard.Capture(new ComponentTableCell(source, typeof(Cost), "_amount"), "_componentsContainer", true);
            payload = ComponentTableClipboard.Decode(payload.Encode());
            Assert.IsNotNull(payload.Paste(new Object[] { assets[0], source }, "_componentsContainer", typeof(Cost), true));
            Assert.AreEqual(10, Cost(0));
            Assert.IsNotNull(payload.Paste(new Object[] { assets[0] }, "_componentsContainer", typeof(TempTitleLocalization), true));
            Assert.IsNull(payload.Paste(new Object[] { assets[0], assets[1] }, "_componentsContainer", typeof(Cost), true));
            Assert.IsTrue(IsShared(assets[0])); Assert.IsTrue(IsShared(assets[1]));
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            Assert.AreEqual(10, Cost(0)); Assert.AreEqual(11, Cost(1));
            source.Container.Remove<Cost>();
            Assert.IsNotNull(payload.Paste(new Object[] { assets[0] }, "_componentsContainer", typeof(Cost), true));
            Assert.IsNull(payload.Paste(new Object[] { assets[0] }, "_componentsContainer", typeof(Cost), false));
            Assert.AreEqual(70, Cost(0)); Assert.IsFalse(IsShared(assets[0]));
        }

        private static bool IsShared(Object owner)
        {
            using (var serialized = new SerializedObject(owner))
                return ComponentEditorOperations.Find(serialized.FindProperty("_componentsContainer"), typeof(Cost)).managedReferenceValue is SharedComponentReference;
        }

        [Test]
        public void ClipboardParser_PreservesQuotedStringsAndRejectsUnevenRows()
        {
            var parsed = ComponentsTableWindow.ParseCells("\"hello\tworld\"\t\"line1\nline2\"\r\n\"a\"\"b\"\tx\r\n");
            CollectionAssert.AreEqual(new[] { "hello\tworld", "line1\nline2" }, parsed[0]);
            CollectionAssert.AreEqual(new[] { "a\"b", "x" }, parsed[1]);
            Assert.Throws<FormatException>(() => ComponentsTableWindow.ParseCells("a\tb\nc"));
        }

        [UnityTest]
        public IEnumerator ExtensionCommand_ReceivesVisibleSelection_AndEditsOnlySelectedCells()
        {
            Columns(typeof(Cost).FullName + ":_amount");
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Pick(assets[0], typeof(Cost), "_amount");
            Pick(assets[1], typeof(Cost), "_amount", EventModifiers.Control);
            double sum = 0;
            using (ComponentsTableExtensions.Register("Selection/Test sum", context =>
            {
                Assert.AreSame(window, context.Window);
                Assert.AreEqual("_componentsContainer", context.ContainerPath);
                Assert.AreEqual(typeof(WeaponAsset), context.AssetType);
                Assert.AreEqual(4, context.VisibleAssets.Count);
                Assert.AreEqual(2, context.SelectedCells.Count);
                foreach (var cell in context.SelectedCells)
                    if (cell.TryGetNumber(out var value)) sum += value;
                Assert.IsNull(context.SetSelectedValues(_ => 40));
            }))
            {
                window.rootVisualElement.Q<ToolbarMenu>("tableMenu:Selection").menu.MenuItems()
                    .OfType<DropdownMenuAction>().Single(action => action.name == "Test sum").Execute();
                Assert.AreEqual(21, sum);
                Assert.AreEqual(40, Cost(0)); Assert.AreEqual(40, Cost(1));
                Assert.AreEqual(12, Cost(2)); Assert.AreEqual(13, Cost(3));
                window.rootVisualElement.Q<ToolbarSearchField>("assetFilter").value = folder + " Row0";
                Assert.AreEqual(1, window.GetContext().VisibleAssets.Count);
                Assert.AreEqual(1, window.GetContext().SelectedCells.Count);
                Assert.AreSame(assets[0], window.GetContext().SelectedCells[0].Owner);
            }
        }

        [UnityTest]
        public IEnumerator SimpleView_ClipboardAndPinnedEditorsKeepTheCorrectTargets()
        {
            window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = true;
            window.position = new Rect(60, 60, 800, 650);
            Columns(typeof(Cost).FullName + ":_amount", typeof(TableCellValues).FullName + ":amount",
                typeof(TableCellValues).FullName + ":weight", typeof(TableCellValues).FullName + ":text");
            yield return Ready(assets[0], typeof(Cost), "_amount");
            Assert.AreEqual("10", Cell(assets[0], typeof(Cost), "_amount").Q<Label>("cellPreview").text);
            Assert.IsEmpty(Table.Query<PropertyField>().ToList());
            Pick(assets[0], typeof(Cost), "_amount");
            Pick(assets[1], typeof(Cost), "_amount", EventModifiers.Control);
            Key(Table, KeyCode.C, '\0', EventModifiers.Command);
            Assert.AreEqual("10\n11", EditorGUIUtility.systemCopyBuffer);
            EditorGUIUtility.systemCopyBuffer = "35";
            Key(Table, KeyCode.V, '\0', EventModifiers.Command);
            yield return WaitFor(() => Cost(0) == 35 && Cost(1) == 35);
            Assert.AreEqual(12, Cost(2));
            Click(Table.Q<Button>("pin:" + typeof(Cost).FullName + ":_amount"));
            yield return WaitFor(() => window.rootVisualElement.Q("pinned:" + typeof(Cost).FullName + ":_amount") != null);
            var pinned = window.rootVisualElement.Q("pinned:" + typeof(Cost).FullName + ":_amount");
            Table.Q<ScrollView>().horizontalScroller.value = 300;
            yield return WaitFor(() => !pinned.ClassListContains("acmp-hidden") && pinned.worldBound.width > 0);
            Assert.IsEmpty(pinned.Query<PropertyField>().ToList());
            Key(Table, KeyCode.F2, '\0');
            IntegerField editor = null;
            yield return WaitFor(() => (editor = pinned.Q<VisualElement>("cell:" + assets[1].EditorId() + ":" + typeof(Cost).FullName + ":_amount")?.Q<IntegerField>())?.worldBound.width > 0);
            editor.value = 44;
            yield return WaitFor(() => Cost(1) == 44);
            Assert.AreEqual(35, Cost(0));
            using (var release = KeyUpEvent.GetPooled(new Event { type = EventType.KeyUp, keyCode = KeyCode.Return })) editor.SendEvent(release);
            yield return WaitFor(() => pinned.Query<PropertyField>().ToList().Count == 0);
            yield return WaitFor(() => Cell(assets[1], typeof(Cost), "_amount").Q<Label>("cellPreview").text == "44");
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            yield return WaitFor(() => Cost(1) == 35 && Cell(assets[1], typeof(Cost), "_amount").Q<Label>("cellPreview").text == "35");
        }

        [UnityTest]
        public IEnumerator SimpleView_ColorSwatches_EditUndoPinAndReadSharedColorsWithoutNativeFields()
        {
            window.position = new Rect(40, 40, 800, 600);
            window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = true;
            var column = typeof(TableCellValues).FullName + ":tint";
            Columns(column, typeof(TableCellValues).FullName + ":amount", typeof(TableCellValues).FullName + ":text", typeof(TableCellValues).FullName + ":asset");
            yield return Ready(assets[0], typeof(TableCellValues), "tint");
            var cell = Cell(assets[0], typeof(TableCellValues), "tint");
            var swatch = cell.Q<ComponentsTableWindow.SimpleColorPreview>("cellPreview");
            Assert.IsNotNull(swatch);
            Assert.AreEqual(Color.red, swatch.Value);
            Assert.AreEqual(PickingMode.Ignore, swatch.pickingMode);
            Assert.AreEqual(cell.contentRect.width, swatch.worldBound.width, 1, "Color should fill the cell's available width.");
            var originalWidth = swatch.worldBound.width;
            Table.columns.First(item => item.name == column).width = 480;
            yield return WaitFor(() => swatch.worldBound.width > originalWidth + 100);
            Assert.AreEqual(cell.contentRect.width, swatch.worldBound.width, 1, "The swatch should follow column resizing.");
            Assert.IsEmpty(Table.Query<PropertyField>().ToList());
            Assert.IsEmpty(Table.Query<ColorField>().ToList());
            var scroll = Table.Q<ScrollView>();
            scroll.horizontalScroller.value = scroll.horizontalScroller.highValue;
            yield return Ready(assets[0], typeof(TableCellValues), "tint");
            Pick(assets[0], typeof(TableCellValues), "tint");
            var selectedBuffers = Resources.FindObjectsOfTypeAll<ComponentEditBuffer>().Length;
            Key(Table, KeyCode.F2, '\0');
            ColorField editor = null;
            yield return WaitFor(() => (editor = Cell(assets[0], typeof(TableCellValues), "tint").Q<ColorField>())?.worldBound.width > 0);
            var translucent = new Color(0.25f, 0.5f, 0.75f, 0.3f);
            editor.value = translucent;
            yield return WaitFor(() => assets[0].ComponentsContainer.Entries.OfType<TableCellValues>().Single().tint == translucent);
            var name = window.rootVisualElement.Q("pinnedAssetNames").Query<Label>().ToList().Single(label => label.text == assets[0].name);
            RowPointer(name, EventType.MouseDown, name.worldBound.center);
            RowPointer(name, EventType.MouseUp, name.worldBound.center);
            yield return WaitFor(() => cell.Q<ColorField>() == null && swatch.Value == translucent);
            Assert.AreSame(swatch, cell.Q<ComponentsTableWindow.SimpleColorPreview>());
            StringAssert.Contains(translucent.ToString("G4"), cell.tooltip);
            Assert.AreEqual(selectedBuffers, Resources.FindObjectsOfTypeAll<ComponentEditBuffer>().Length);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            yield return WaitFor(() => swatch.Value == Color.red);
            scroll.horizontalScroller.value = scroll.horizontalScroller.highValue;
            var pin = Table.Q<Button>("pin:" + column);
            yield return WaitFor(() => pin.panel.Pick(pin.worldBound.center) == pin);
            Click(pin);
            VisualElement pinned = null;
            yield return WaitFor(() => (pinned = window.rootVisualElement.Q("pinned:" + column)) != null);
            Table.Q<ScrollView>().horizontalScroller.value = 200;
            yield return WaitFor(() => !pinned.ClassListContains("acmp-hidden") && pinned.worldBound.width > 0);
            var copy = pinned.Q(cell.name).Q<ComponentsTableWindow.SimpleColorPreview>();
            Assert.AreEqual(Color.red, copy.Value);
            Assert.AreEqual(pinned.Q(cell.name).contentRect.width, copy.worldBound.width, 1);
            Assert.IsEmpty(pinned.Query<PropertyField>().ToList());
            var source = ScriptableObject.CreateInstance<ComponentsAsset>();
            source.Container.Add<TableCellValues>().tint = Color.clear;
            AssetDatabase.CreateAsset(source, folder + "/SharedColors.asset");
            ComponentEditorOperations.FromAsset(new Object[] { assets[2] }, "_componentsContainer", typeof(TableCellValues), source, true, true);
            window.Refresh(true);
            yield return WaitFor(() => Cell(assets[2], typeof(TableCellValues), "tint")?.Q<ComponentsTableWindow.SimpleColorPreview>()?.Value == Color.clear);
            var shared = Cell(assets[2], typeof(TableCellValues), "tint");
            var sharedSwatch = shared.Q<ComponentsTableWindow.SimpleColorPreview>();
            Assert.AreEqual(Color.clear, sharedSwatch.Value);
            Assert.IsNotNull(shared.Q<Button>("sharedSourcePicker"));
            source.Container.TryGet(out TableCellValues sharedValues); sharedValues.tint = Color.yellow;
            EditorUtility.SetDirty(source); window.Refresh(false);
            yield return WaitFor(() => sharedSwatch.Value == Color.yellow);
            Assert.IsEmpty(Table.Query<ColorField>().ToList());
            Assert.AreEqual(selectedBuffers, Resources.FindObjectsOfTypeAll<ComponentEditBuffer>().Length);
        }

        [UnityTest]
        public IEnumerator Themes_NativeEditors_KeepTargetsAndReadableColors() => ExerciseThemes(false);

        [UnityTest]
        public IEnumerator ToolbarExtension_TracksCellSelectionAndFilters_RevalidatesClicks_AndSupportsUndo()
        {
            var allow = true; var calls = 0; string error = null;
            using (ComponentsTableExtensions.RegisterToolbarButton("tests.increment", "Increment", context =>
                {
                    calls++; error = context.SetSelectedValues(cell => { cell.TryGetValue(out var value); return (int)value + 1; });
                }, context => allow && context.SelectedCells.Count > 0 && context.SelectedCells.All(cell => cell.CanEdit && cell.ValueType == typeof(int))))
            {
                yield return Ready(assets[0], typeof(Cost), "_amount");
                var button = window.rootVisualElement.Q<Button>("tableToolbarButton:tests.increment");
                Assert.IsFalse(button.enabledSelf);
                Pick(assets[0], typeof(Cost), "_amount"); Assert.IsTrue(button.enabledSelf);
                allow = false; Click(button);
                Assert.AreEqual(0, calls, "Execution must revalidate even before a displayed button's state refreshes.");
                Assert.AreEqual(10, Cost(0));
                window.Refresh(false); Assert.IsFalse(button.enabledSelf);
                allow = true; window.Refresh(false); Assert.IsTrue(button.enabledSelf);
                Click(button); Assert.AreEqual(1, calls); Assert.IsNull(error); Assert.AreEqual(11, Cost(0));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                yield return WaitFor(() => Cost(0) == 10);
                window.rootVisualElement.Q<ToolbarSearchField>("assetFilter").value = folder + " Row3";
                Assert.IsFalse(button.enabledSelf, "Filtering away selected cells updates validation.");
                Assert.AreSame(button, window.rootVisualElement.Q<Button>(button.name), "Selection and data updates must not rebuild toolbar buttons.");
                Assert.IsEmpty(window.GetContext().SelectedCells);
            }
        }

        [UnityTest]
        public IEnumerator ToolbarExtension_ContainsCallbackAndValidatorFailures()
        {
            yield return Ready(assets[0], typeof(Cost), "_amount");
            using (ComponentsTableExtensions.RegisterToolbarButton("tests.failure", "Fail", _ => throw new InvalidOperationException("Toolbar probe")))
            {
                yield return null;
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Toolbar probe");
                Assert.DoesNotThrow(() => Click(window.rootVisualElement.Q<Button>("tableToolbarButton:tests.failure")));
                StringAssert.Contains("Command failed: Fail", window.rootVisualElement.Q<HelpBox>("clipboardFeedback").text);
                Assert.AreEqual(10, Cost(0));
            }
            var failValidation = false; var calls = 0;
            using (ComponentsTableExtensions.RegisterToolbarButton("tests.validator", "Validate", _ => calls++,
                _ => failValidation ? throw new InvalidOperationException("Toolbar validator probe") : true))
            {
                yield return null;
                failValidation = true;
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Toolbar validator probe");
                Assert.DoesNotThrow(() => Click(window.rootVisualElement.Q<Button>("tableToolbarButton:tests.validator")));
                Assert.AreEqual(0, calls);
                failValidation = false;
            }
        }

        [UnityTest]
        public IEnumerator Themes_SimpleView_KeepTargetsAndReadableColors() => ExerciseThemes(true);

        private IEnumerator ExerciseThemes(bool simple)
        {
            var key = ComponentsTableThemes.PreferenceKey;
            var hadPreference = EditorPrefs.HasKey(key);
            var previous = EditorPrefs.GetString(key);
            ComponentsTableHelpWindow help = null;
            try
            {
                window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = simple;
                yield return Ready(assets[1], typeof(Cost), "_amount");
                Pick(assets[1], typeof(Cost), "_amount");
                var inspectorToggle = window.rootVisualElement.Q<Button>("showInspector");
                if (!inspectorToggle.ClassListContains("acmp-inspector-open")) Click(inspectorToggle);
                var inspector = window.rootVisualElement.Q<ScrollView>("selectionEditor");
                IntegerField inspectorField = null;
                yield return WaitFor(() => (inspectorField = inspector.Query<VisualElement>(className: "acmp-row").ToList()
                    .FirstOrDefault(row => row.userData as Type == typeof(Cost))?.Q<IntegerField>())?.worldBound.width > 0);
                var originalCells = Table.Query<PropertyField>().ToList();
                var buffers = Resources.FindObjectsOfTypeAll<ComponentEditBuffer>().Length;
                help = EditorWindow.GetWindow<ComponentsTableHelpWindow>(true, "Table help", true);
                yield return null;
                foreach (var theme in ComponentsTableThemes.Choices)
                {
                    ExecuteMenu("View", "Theme/" + theme.Label);
                    yield return null; yield return null;
                    Assert.AreEqual(theme.Id, ComponentsTableThemes.Current.Id);
                    Assert.AreSame(assets[1], window.GetContext().SelectedCells.Single().Owner);
                    Assert.AreEqual(11, Cost(1));
                    Assert.AreEqual(buffers, Resources.FindObjectsOfTypeAll<ComponentEditBuffer>().Length);
                    CollectionAssert.AreEquivalent(originalCells, Table.Query<PropertyField>().ToList());
                    var menu = window.rootVisualElement.Q<ToolbarMenu>("tableMenu:View");
                    var actions = menu.menu.MenuItems().OfType<DropdownMenuAction>().Where(action => action.name.StartsWith("Theme/")).ToArray();
                    foreach (var action in actions) action.UpdateActionStatus(null);
                    Assert.AreEqual("Theme/" + theme.Label, actions.Single(action => (action.status & DropdownMenuAction.Status.Checked) != 0).name);
                    if (theme.Id == "unity") { Assert.IsFalse(window.rootVisualElement.ClassListContains("acmp-table-themed")); continue; }
                    Assert.IsTrue(help.rootVisualElement.ClassListContains(theme.ClassName));
                    Assert.AreEqual(window.rootVisualElement.resolvedStyle.backgroundColor, help.rootVisualElement.resolvedStyle.backgroundColor);
                    foreach (var renderedCell in Table.Query<VisualElement>(className: "acmp-table-cell").ToList().Where(item => item.worldBound.width > 0))
                    {
                        Assert.AreEqual(1f, renderedCell.resolvedStyle.backgroundColor.a, 0.001f,
                            theme.Label + " row backgrounds must not expose Unity's underlying dark stripes: " + renderedCell.name);
                        if (simple && renderedCell.Q<Label>("cellPreview") is Label text)
                            Assert.GreaterOrEqual(Contrast(text.resolvedStyle.color, renderedCell.resolvedStyle.backgroundColor), 4.5,
                                theme.Label + " every row and column group should remain readable: " + renderedCell.name);
                    }
                    var cell = Cell(assets[1], typeof(Cost), "_amount");
                    var value = simple ? (VisualElement)cell.Q<Label>("cellPreview") : cell.Q<IntegerField>().Q("unity-text-input");
                    var background = simple ? cell.resolvedStyle.backgroundColor : value.resolvedStyle.backgroundColor;
                    Assert.GreaterOrEqual(Contrast(value.resolvedStyle.color, background), 4.5, theme.Label + " cell text should remain readable.");
                    var inspectorInput = inspectorField.Q("unity-text-input");
                    Assert.GreaterOrEqual(Contrast(inspectorInput.resolvedStyle.color, inspectorInput.resolvedStyle.backgroundColor), 4.5,
                        theme.Label + " nested Inspector fields should follow the palette.");
                    Assert.AreEqual(value.resolvedStyle.color, inspectorInput.resolvedStyle.color);
                    var search = window.rootVisualElement.Q<ToolbarSearchField>("assetFilter");
                    var searchInput = search.Q("unity-text-input");
                    Assert.AreEqual(searchInput.resolvedStyle.backgroundColor, search.resolvedStyle.backgroundColor,
                        theme.Label + " must cover the entire search field, including its icon and clear button.");
                    foreach (var icon in search.Query<Button>().ToList())
                    {
                        Assert.AreEqual(0f, icon.resolvedStyle.backgroundColor.a, 0.001f,
                            theme.Label + " search icons must not inherit an opaque Editor-skin background.");
                        Assert.GreaterOrEqual(Contrast(icon.resolvedStyle.unityBackgroundImageTintColor, search.resolvedStyle.backgroundColor), 4.5,
                            theme.Label + " search and clear icons must contrast with the search field.");
                        Assert.IsNotNull(icon.resolvedStyle.backgroundImage.texture, "Nonempty search retains its native icons.");
                    }
                    foreach (var field in window.rootVisualElement.Query<ObjectField>().ToList().Where(item => item.worldBound.width > 0))
                    {
                        var selector = field.Q(className: "unity-object-field__selector");
                        var input = field.Q(className: "unity-object-field__input");
                        Assert.AreEqual(0f, selector.resolvedStyle.backgroundColor.a, 0.001f,
                            theme.Label + " toolbar, cell and Inspector pickers must not retain a dark tile.");
                        Assert.GreaterOrEqual(Contrast(selector.resolvedStyle.unityBackgroundImageTintColor, input.resolvedStyle.backgroundColor), 4.5,
                            theme.Label + " object-picker icons must follow the field palette.");
                        Assert.IsNotNull(selector.resolvedStyle.backgroundImage.texture, "Keep the native object-picker icon.");
                        Assert.AreEqual(PickingMode.Position, selector.pickingMode, "The picker must remain clickable.");
                    }
                    var simpleToggle = window.rootVisualElement.Q<ToolbarToggle>("simpleView");
                    if (simple) Assert.Greater(simpleToggle.resolvedStyle.backgroundColor.r, simpleToggle.resolvedStyle.backgroundColor.b);
                }
                window.Close(); window = null;
                ComponentsTableWindow.OpenFor(new Object[] { assets[0] }, "_componentsContainer");
                window = EditorWindow.GetWindow<ComponentsTableWindow>();
                window.rootVisualElement.Q<ToolbarSearchField>("assetFilter").value = folder;
                yield return Ready(assets[0], typeof(Cost), "_amount");
                Assert.IsTrue(window.rootVisualElement.ClassListContains("acmp-theme-one-dark"), "Reopening must restore the saved theme.");
                ExecuteMenu("View", "Theme/Unity Editor");
                yield return null;
                Assert.IsFalse(window.rootVisualElement.ClassListContains("acmp-table-themed"));
            }
            finally
            {
                if (help != null) help.Close();
                if (hadPreference) EditorPrefs.SetString(key, previous);
                else EditorPrefs.DeleteKey(key);
            }
        }

        [UnityTest]
        public IEnumerator Themes_SimpleView_HighlightCoversToggleWithoutInnerBackground()
        {
            var key = ComponentsTableThemes.PreferenceKey;
            var hadPreference = EditorPrefs.HasKey(key);
            var previous = EditorPrefs.GetString(key);
            try
            {
                window.rootVisualElement.Q<ToolbarToggle>("simpleView").value = true;
                yield return Ready(assets[0], typeof(Cost), "_amount");
                foreach (var theme in ComponentsTableThemes.Choices.Where(item => item.Id != "unity"))
                {
                    ExecuteMenu("View", "Theme/" + theme.Label);
                    yield return null; yield return null;
                    var toggle = window.rootVisualElement.Q<ToolbarToggle>("simpleView");
                    Assert.Greater(toggle.resolvedStyle.backgroundColor.a, 0f, theme.Label + " should highlight the whole toggle.");
                    foreach (var child in toggle.Query<VisualElement>().ToList().Where(item => item != toggle))
                        Assert.AreEqual(0f, child.resolvedStyle.backgroundColor.a, 0.001f,
                            theme.Label + " must not add a separate background under the text: " + string.Join(" ", child.GetClasses()));
                }
            }
            finally
            {
                if (hadPreference) EditorPrefs.SetString(key, previous);
                else EditorPrefs.DeleteKey(key);
            }
        }

        private static double Contrast(Color a, Color b)
        {
            Func<float, double> linear = value => value <= 0.04045f ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
            Func<Color, double> luminance = color => 0.2126 * linear(color.r) + 0.7152 * linear(color.g) + 0.0722 * linear(color.b);
            var first = luminance(a); var second = luminance(b);
            return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
        }

        private void ExecuteMenu(string menu, string action) => window.rootVisualElement.Q<ToolbarMenu>("tableMenu:" + menu).menu.MenuItems()
            .OfType<DropdownMenuAction>().Single(item => item.name == action).Execute();

        private int Cost(int index) { assets[index].ComponentsContainer.TryGet(out Cost cost); return cost.Amount; }
        private TableCellValues Values(int index) { assets[index].ComponentsContainer.TryGet(out TableCellValues values); return values; }
        private VisualElement Cell(Object owner, Type type, string path) => Table.Q<VisualElement>("cell:" + owner.EditorId() + ":" + type.FullName + ":" + path);
        private void Columns(params string[] names) { foreach (var column in Table.columns) column.visible = column.name == "asset" || names.Contains(column.name); }
        private IEnumerator Ready(Object owner, Type type, string path)
        {
            yield return null; yield return null;
            yield return WaitFor(() =>
            {
                var cell = Cell(owner, type, path);
                if (cell == null || cell.worldBound.width <= 0) return false;
                var hit = cell.panel.Pick(cell.worldBound.center);
                return hit == cell || cell.Contains(hit);
            });
        }
        private void Pick(Object owner, Type type, string path, EventModifiers modifiers = EventModifiers.None)
        {
            var cell = Cell(owner, type, path); Assert.IsNotNull(cell);
            using (var evt = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = cell.worldBound.center, modifiers = modifiers })) cell.SendEvent(evt);
            using (var evt = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = cell.worldBound.center, modifiers = modifiers })) cell.SendEvent(evt);
        }
        private static IEnumerator TypeValue(IntegerField field, string text, bool focus = true)
        {
            field.isDelayed = true;
            if (focus) field.Q("unity-text-input")?.Q<TextElement>()?.Focus();
            field.SelectAll(); yield return null;
            foreach (var ch in text) Key(field.Q("unity-text-input"), (KeyCode)((int)KeyCode.Alpha0 + ch - '0'), ch);
            Key(field.Q("unity-text-input"), KeyCode.Return, '\n'); yield return null;
        }
        private static IEnumerator TypeText(TextField field, string text)
        {
            field.isDelayed = true; field.Q("unity-text-input")?.Q<TextElement>()?.Focus(); field.SelectAll(); yield return null;
            foreach (var ch in text) Key(field.Q("unity-text-input"), KeyCode.None, ch);
            Key(field.Q("unity-text-input"), KeyCode.Return, '\n'); yield return null;
        }
        private static void Key(VisualElement input, KeyCode code, char ch, EventModifiers modifiers = EventModifiers.None)
        {
            using (var evt = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = code, character = ch, modifiers = modifiers })) input.SendEvent(evt);
            using (var evt = KeyUpEvent.GetPooled(new Event { type = EventType.KeyUp, keyCode = code, character = ch, modifiers = modifiers })) input.SendEvent(evt);
        }
        private static void Click(Button button)
        {
            Assert.IsNotNull(button);
            using (var evt = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
            using (var evt = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(evt);
        }
        private static IEnumerator WaitFor(Func<bool> condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            var deadline = EditorApplication.timeSinceStartup + 5;
            while (!condition() && EditorApplication.timeSinceStartup < deadline) yield return null;
            Assert.IsTrue(condition(), "Cell UI state at line " + line);
        }
    }
}
