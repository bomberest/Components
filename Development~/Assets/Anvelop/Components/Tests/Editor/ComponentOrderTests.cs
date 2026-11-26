using System;
using System.Collections;
using System.IO;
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
    public sealed class ComponentOrderTests
    {
        private ComponentOrderSettings Settings => ComponentOrderSettings.instance;
        private string settingsJson, settingsPath, viewsJson, folder;
        private byte[] settingsFile;
        private bool hadViews;
        private ComponentOrderWindow orderWindow;
        private ComponentsTableWindow tableWindow;

        [SetUp]
        public void SetUp()
        {
            settingsJson = EditorJsonUtility.ToJson(Settings);
            settingsPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../ProjectSettings/AnvelopComponentOrder.asset"));
            settingsFile = File.Exists(settingsPath) ? File.ReadAllBytes(settingsPath) : null;
            Settings.ResetAll(); Undo.ClearUndo(Settings);
            hadViews = EditorPrefs.HasKey(ComponentsTableWindow.ViewsPreferenceKey);
            viewsJson = EditorPrefs.GetString(ComponentsTableWindow.ViewsPreferenceKey);
            EditorPrefs.DeleteKey(ComponentsTableWindow.ViewsPreferenceKey);
        }

        [TearDown]
        public void TearDown()
        {
            if (orderWindow != null) orderWindow.Close();
            if (tableWindow != null) tableWindow.Close();
            Undo.ClearUndo(Settings); EditorJsonUtility.FromJsonOverwrite(settingsJson, Settings); Settings.NotifyChanges();
            if (settingsFile != null) File.WriteAllBytes(settingsPath, settingsFile); else File.Delete(settingsPath);
            if (hadViews) EditorPrefs.SetString(ComponentsTableWindow.ViewsPreferenceKey, viewsJson);
            else EditorPrefs.DeleteKey(ComponentsTableWindow.ViewsPreferenceKey);
            if (folder != null) AssetDatabase.DeleteAsset(folder);
        }

        [Test]
        public void DefaultsAndResetsUseScriptOrder_WithoutChangingRuntimeSorting()
        {
            IComponent[] values = { new Cost(), new Speed(), new Ammo(), new Power(), new TempTitleLocalization(), null };
            foreach (var left in values)
                foreach (var right in values)
                    Assert.AreEqual(Math.Sign(ComponentsContainer.Compare(left, right)), Math.Sign(Settings.CompareWithinGroups(left, right)));
            CollectionAssert.AreEqual(new[] { typeof(TempTitleLocalization), typeof(Cost), typeof(Ammo), typeof(Power), typeof(Speed), null },
                values.OrderBy(component => component, System.Collections.Generic.Comparer<IComponent>.Create(Settings.Compare))
                    .Select(ComponentsContainer.ComponentType).ToArray());
            Settings.SetOrder(typeof(Speed), -50); Settings.SetOrder(typeof(Ammo), 100);
            Assert.Less(Settings.Compare(new Speed(), new Ammo()), 0);
            Assert.Greater(ComponentsContainer.Compare(new Speed(), new Ammo()), 0);
            Settings.Reset(typeof(Speed));
            Assert.AreEqual(((IComponentOrder)new Speed()).Order, Settings.Order(new Speed()));
            Assert.IsTrue(Settings.TryGetOrder(typeof(Ammo), out var order)); Assert.AreEqual(100, order);
            Settings.ResetAll(); Assert.IsFalse(Settings.HasOverrides);
            Assert.Less(Settings.Compare(new Ammo(), new Speed()), 0);
        }

        [Test]
        public void OverridesAreSavedAndUndoRedoNotifiesConsumers()
        {
            var fingerprint = Settings.Fingerprint; var changed = 0;
            Action onChanged = () => changed++; ComponentOrderSettings.Changed += onChanged;
            try
            {
                Undo.IncrementCurrentGroup(); Settings.SetOrder(typeof(Power), -27); Undo.FlushUndoRecordObjects();
                Assert.AreNotEqual(fingerprint, Settings.Fingerprint);
                StringAssert.Contains(typeof(Power).FullName, File.ReadAllText(settingsPath));
                StringAssert.Contains("Order: -27", File.ReadAllText(settingsPath));
                Undo.PerformUndo(); Assert.IsFalse(Settings.TryGetOrder(typeof(Power), out _));
                Assert.AreEqual(fingerprint, Settings.Fingerprint);
                Undo.PerformRedo(); Assert.AreEqual(-27, Settings.Order(new Power()));
                Assert.AreEqual(3, changed);
            }
            finally { ComponentOrderSettings.Changed -= onChanged; }
        }

        [Test]
        public void ReorderingWorksAcrossGroups_AndHandlesExtremeOrders()
        {
            Settings.SetOrder(typeof(Ammo), int.MaxValue); Settings.SetOrder(typeof(Power), int.MaxValue);
            Settings.SetOrder(typeof(Speed), int.MaxValue);
            IComponent[] desired = { new Speed(), new Ammo(), new Power() };
            Settings.Reorder(desired);
            CollectionAssert.AreEqual(desired, desired.OrderBy(component => component,
                System.Collections.Generic.Comparer<IComponent>.Create(Settings.Compare)).ToArray());
            Assert.That(Settings.Order(new Power()), Is.EqualTo(int.MaxValue));
            IComponent[] crossGroup = { new Cost(), new TempTitleLocalization(), new Speed(), new ColorComponent(), new Ammo() };
            Settings.Reorder(crossGroup);
            CollectionAssert.AreEqual(crossGroup, crossGroup.OrderBy(component => component,
                System.Collections.Generic.Comparer<IComponent>.Create(Settings.Compare)).ToArray());
            Settings.SetOrder(typeof(Ammo), 10); Settings.SetOrder(typeof(Cost), 10); Settings.SetOrder(typeof(IconComponent), 10);
            Assert.Less(Settings.Compare(new Ammo(), new Cost()), 0, "Equal orders must sort by name, regardless of group.");
            Assert.Less(Settings.Compare(new Cost(), new IconComponent()), 0, "Ungrouped components participate in the same order.");
        }

        [Test]
        public void EditorSortUsesOverridesForLocalAndSharedComponents()
        {
            var asset = ScriptableObject.CreateInstance<WeaponAsset>();
            var source = ScriptableObject.CreateInstance<ComponentsAsset>();
            try
            {
                source.Container.Add<Speed>(); asset.ComponentsContainer.Add<Ammo>(); asset.ComponentsContainer.Add<Power>();
                ComponentEditorOperations.FromAsset(new Object[] { asset }, "_componentsContainer", typeof(Speed), source, true);
                Settings.SetOrder(typeof(Speed), -10);
                using (var serialized = new SerializedObject(asset))
                {
                    ComponentEditorOperations.Sort(ComponentEditorOperations.List(serialized.FindProperty("_componentsContainer")));
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    var list = ComponentEditorOperations.List(serialized.FindProperty("_componentsContainer"));
                    var raw = Enumerable.Range(0, list.arraySize).Select(index => list.GetArrayElementAtIndex(index).managedReferenceValue as IComponent).ToArray();
                    CollectionAssert.AreEqual(new[] { typeof(Speed), typeof(Ammo), typeof(Power) }, raw.Select(ComponentsContainer.ComponentType).ToArray());
                    Assert.IsInstanceOf<SharedComponentReference>(raw[0]);
                    Assert.AreEqual(-10, Settings.Order(raw[0]));
                }
            }
            finally { Object.DestroyImmediate(asset); Object.DestroyImmediate(source); }
        }

        [UnityTest]
        public IEnumerator InspectorsUpdateOrderForSingleAndMultipleObjects()
        {
            RequireGraphics();
            var first = ScriptableObject.CreateInstance<WeaponAsset>(); var second = ScriptableObject.CreateInstance<WeaponAsset>();
            var inspector = ScriptableObject.CreateInstance<RequirementsDrawerTestWindow>();
            try
            {
                foreach (var asset in new[] { first, second }) { asset.ComponentsContainer.Add<Ammo>(); asset.ComponentsContainer.Add<Speed>(); }
                using (var single = new SerializedObject(first))
                using (var multiple = new SerializedObject(new Object[] { first, second }))
                {
                    var singleRoot = new ComponentsDrawer().CreatePropertyGUI(single.FindProperty("_componentsContainer"));
                    var multiRoot = new ComponentsDrawer().CreatePropertyGUI(multiple.FindProperty("_componentsContainer"));
                    inspector.rootVisualElement.Add(singleRoot); inspector.rootVisualElement.Add(multiRoot); inspector.ShowUtility();
                    yield return WaitFor(() => singleRoot.Query<PropertyField>(className: "acmp-component-field").ToList().Count == 2
                        && multiRoot.Query<PropertyField>(className: "acmp-component-field").ToList().Count == 2);
                    Settings.SetOrder(typeof(Speed), -10);
                    yield return WaitFor(() => singleRoot.Query<PropertyField>(className: "acmp-component-field").First().tooltip == typeof(Speed).FullName
                        && multiRoot.Query<PropertyField>(className: "acmp-component-field").First().tooltip == typeof(Speed).FullName);
                    Settings.Reset(typeof(Speed));
                    yield return WaitFor(() => singleRoot.Query<PropertyField>(className: "acmp-component-field").First().tooltip == typeof(Ammo).FullName
                        && multiRoot.Query<PropertyField>(className: "acmp-component-field").First().tooltip == typeof(Ammo).FullName);
                }
            }
            finally { inspector.Close(); Object.DestroyImmediate(first); Object.DestroyImmediate(second); }
        }

        [UnityTest]
        public IEnumerator ComponentsWithoutOrderInterfaceCanBeEditedAndReset()
        {
            RequireGraphics(); ComponentOrderWindow.OpenWindow(); orderWindow = EditorWindow.GetWindow<ComponentOrderWindow>();
            orderWindow.position = new Rect(80, 80, 600, 420);
            var root = orderWindow.rootVisualElement;
            var search = root.Q<ToolbarSearchField>("componentOrderSearch"); search.value = "BulletPrefabComponent";
            yield return WaitFor(() => root.Q("componentOrder:" + typeof(BulletPrefabComponent).FullName)?.worldBound.height > 0);
            var row = root.Q("componentOrder:" + typeof(BulletPrefabComponent).FullName);
            var order = row.Q<IntegerField>("componentOrder");
            Assert.IsFalse(typeof(IComponentOrder).IsAssignableFrom(typeof(BulletPrefabComponent)));
            Assert.IsTrue(order.enabledInHierarchy); Assert.AreEqual(0, order.value);
            order.value = 50;
            yield return WaitFor(() => Settings.Order(new BulletPrefabComponent()) == 50);
            Assert.Greater(Settings.Compare(new BulletPrefabComponent(), new Ammo()), 0);
            yield return WaitFor(() => root.Q("componentOrder:" + typeof(BulletPrefabComponent).FullName).Q<Button>("resetComponentOrder").worldBound.width > 0);
            Click(root.Q("componentOrder:" + typeof(BulletPrefabComponent).FullName).Q<Button>("resetComponentOrder"));
            yield return WaitFor(() => Settings.Order(new BulletPrefabComponent()) == 0);
            Assert.IsFalse(Settings.TryGetOrder(typeof(BulletPrefabComponent), out _));

            search.value = "Cost";
            yield return WaitFor(() => root.Q("componentOrder:" + typeof(Cost).FullName)?.worldBound.height > 0);
            root.Q("componentOrder:" + typeof(Cost).FullName).Q<IntegerField>("componentOrder").value = -20;
            Assert.AreEqual(-20, Settings.Order(new Cost()));
            Assert.Less(Settings.Compare(new Cost(), new ColorComponent()), 0);
            Assert.Less(Settings.Compare(new Cost(), new TempTitleLocalization()), 0);
        }

        [UnityTest]
        public IEnumerator WindowEditsAndResetsOrders_AndListReorderingUpdatesSettings()
        {
            RequireGraphics(); ComponentOrderWindow.OpenWindow(); orderWindow = EditorWindow.GetWindow<ComponentOrderWindow>();
            orderWindow.position = new Rect(80, 80, 600, 420);
            var root = orderWindow.rootVisualElement;
            var list = root.Q<ListView>("componentOrderList"); var search = root.Q<ToolbarSearchField>("componentOrderSearch");
            search.value = "Ammo";
            yield return WaitFor(() => root.Q("componentOrder:" + typeof(Ammo).FullName)?.worldBound.height > 0);
            var row = root.Q("componentOrder:" + typeof(Ammo).FullName);
            Assert.AreEqual(1, list.itemsSource.Count); Assert.IsFalse(list.reorderable);
            Assert.AreEqual(((IComponentOrder)new Ammo()).Order.ToString(), row.Q<Label>("scriptOrder").text);
            row.Q<IntegerField>("componentOrder").value = -30;
            yield return WaitFor(() => root.Q("componentOrder:" + typeof(Ammo).FullName).Q<Button>("resetComponentOrder").enabledSelf);
            yield return WaitFor(() => root.Q("componentOrder:" + typeof(Ammo).FullName).Q<Button>("resetComponentOrder").worldBound.width > 0);
            Assert.AreEqual(-30, Settings.Order(new Ammo()));
            Click(root.Q("componentOrder:" + typeof(Ammo).FullName).Q<Button>("resetComponentOrder"));
            Assert.IsFalse(Settings.TryGetOrder(typeof(Ammo), out _), "Reset should remove the override immediately.");
            yield return WaitFor(() => root.Q("componentOrder:" + typeof(Ammo).FullName).Q<IntegerField>("componentOrder").value == ((IComponentOrder)new Ammo()).Order);
            Assert.IsFalse(Settings.TryGetOrder(typeof(Ammo), out _));
            search.value = ""; Assert.IsTrue(list.reorderable);
            var entries = list.itemsSource.Cast<object>().ToArray();
            var from = Array.FindIndex(entries, entry => EntryType(entry) == typeof(IconComponent));
            var to = Array.FindIndex(entries, entry => EntryType(entry) == typeof(TempTitleLocalization));
            list.viewController.Move(from, to);
            yield return WaitFor(() => Settings.Compare(new IconComponent(), new TempTitleLocalization()) < 0);
            Click(root.Q<Button>("resetAllComponentOrders"));
            yield return WaitFor(() => !Settings.HasOverrides);
            Assert.AreEqual(((IComponentOrder)new Speed()).Order, Settings.Order(new Speed()));
        }

        [UnityTest]
        public IEnumerator TableUpdatesLive_AndTabsKeepColumnPreferencesWithNewOrder()
        {
            RequireGraphics(); var name = "ComponentOrderTest_" + Guid.NewGuid().ToString("N"); folder = "Assets/" + name;
            AssetDatabase.CreateFolder("Assets", name);
            var asset = ScriptableObject.CreateInstance<WeaponAsset>();
            asset.ComponentsContainer.Add<Ammo>(); asset.ComponentsContainer.Add<Power>(); asset.ComponentsContainer.Add<Speed>();
            asset.ComponentsContainer.Add<Cost>(); asset.ComponentsContainer.Add<ColorComponent>(); asset.ComponentsContainer.Add<TempTitleLocalization>();
            AssetDatabase.CreateAsset(asset, folder + "/Weapon.asset");
            ComponentsTableWindow.OpenFor(new Object[] { asset }, "_componentsContainer");
            tableWindow = EditorWindow.GetWindow<ComponentsTableWindow>(); tableWindow.position = new Rect(80, 80, 1000, 500);
            var root = tableWindow.rootVisualElement; var table = root.Q<MultiColumnListView>("assetTable");
            var ammo = typeof(Ammo).FullName + ":_amount"; var speed = typeof(Speed).FullName + ":_amount";
            var cost = typeof(Cost).FullName + ":_amount"; var title = typeof(TempTitleLocalization).FullName + ":_value";
            var color = typeof(ColorComponent).FullName + ":_color";
            yield return WaitFor(() => table.columns.Any(column => column.name == speed));
            Assert.Less(DisplayIndex(title), DisplayIndex(color)); Assert.Less(DisplayIndex(color), DisplayIndex(cost));
            Assert.Less(DisplayIndex(cost), DisplayIndex(ammo));
            root.Q<ToolbarSearchField>("assetFilter").value = folder;
            table.columns.First(column => column.name == ammo).width = 280;
            var first = root.Query<Button>(className: "acmp-view-tab").First().name;
            Click(root.Q<Button>("addTableView"));
            yield return WaitFor(() => root.Query<Button>(className: "acmp-view-tab").ToList().Count == 2);
            Settings.SetOrder(typeof(Cost), -100); Settings.SetOrder(typeof(Speed), -40);
            yield return WaitFor(() => DisplayIndex(cost) < DisplayIndex(speed) && DisplayIndex(speed) < DisplayIndex(title));
            Click(root.Q<Button>(first));
            yield return WaitFor(() => root.Q<ToolbarSearchField>("assetFilter").value == folder
                && DisplayIndex(cost) < DisplayIndex(speed) && DisplayIndex(speed) < DisplayIndex(title));
            Assert.AreEqual(280, table.columns.First(column => column.name == ammo).width.value);
            Settings.ResetAll(); yield return WaitFor(() => DisplayIndex(title) < DisplayIndex(cost) && DisplayIndex(ammo) < DisplayIndex(speed));
        }

        private int DisplayIndex(string key) => ((System.Collections.Generic.List<string>)typeof(ComponentsTableWindow)
            .GetField("_displayColumnKeys", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tableWindow)).IndexOf(key);
        private static Type EntryType(object entry) => (Type)entry.GetType().GetField("Type", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(entry);
        private static void RequireGraphics()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics.");
        }
        private static void Click(Button button)
        {
            using (var down = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(down);
            using (var up = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(up);
        }
        private static IEnumerator WaitFor(Func<bool> condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            var deadline = EditorApplication.timeSinceStartup + 5;
            while (!condition() && EditorApplication.timeSinceStartup < deadline) yield return null;
            Assert.IsTrue(condition(), "Timed out waiting for UI update at line " + line);
        }
    }
}
