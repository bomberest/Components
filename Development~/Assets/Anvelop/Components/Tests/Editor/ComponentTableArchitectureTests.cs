using System;
using System.Collections.Generic;
using System.Linq;
using Anvelop.Components.Editor;
using Anvelop.Components.Samples;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Tests
{
    public sealed class TableAlternateContainerAsset : ScriptableObject
    {
        public ComponentsContainer values = new ComponentsContainer();
        public int marker;
    }

    public sealed class ComponentTableArchitectureTests
    {
        [Test]
        public void SharedFilter_UsesTheSourcesContainer_AndFollowsReplacement()
        {
            var source = ScriptableObject.CreateInstance<ComponentsAsset>();
            var owner = ScriptableObject.CreateInstance<TableAlternateContainerAsset>();
            try
            {
                source.Container.Add<Cost>().Amount = 20;
                owner.values.AddReference(source, typeof(Cost));
                var cell = new ComponentTableCell(owner, typeof(Cost), "_amount");
                var filter = ComponentTableFilter.Compile("cost.amount > 10", "values", new[] { cell });
                Assert.IsEmpty(filter.Problems);
                Assert.AreEqual(20, ComponentTableCells.Read(cell, "values", property => property.intValue));
                Assert.IsTrue(filter.Matches(owner, ""));
                source.Container.Remove<Cost>(); source.Container.Add<Cost>().Amount = 5;
                Assert.IsFalse(filter.Matches(owner, ""));
                source.Container.Remove<Cost>();
                Assert.IsFalse(filter.Matches(owner, ""));
            }
            finally { Object.DestroyImmediate(owner); Object.DestroyImmediate(source); }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FailedBatch_RollsBackEarlierOwners_AndPreservesEarlierUndo(bool newGroup)
        {
            var first = ScriptableObject.CreateInstance<TableAlternateContainerAsset>();
            var second = ScriptableObject.CreateInstance<TableAlternateContainerAsset>();
            try
            {
                Undo.IncrementCurrentGroup(); Undo.RecordObject(first, "Earlier change"); first.marker = 7;
                Undo.FlushUndoRecordObjects();
                Assert.Throws<InvalidOperationException>(() => ComponentEditorOperations.Edit(new Object[] { first, second }, "values", "Failing edit", container =>
                {
                    if (container.serializedObject.targetObject == second) throw new InvalidOperationException("Second owner failed");
                    ComponentEditorOperations.Add(container, typeof(Cost));
                }, newGroup));
                Assert.IsFalse(first.values.Has<Cost>());
                Assert.IsFalse(second.values.Has<Cost>());
                Assert.AreEqual(7, first.marker);
                Undo.PerformUndo(); Assert.AreEqual(0, first.marker);
                Undo.PerformRedo(); Assert.AreEqual(7, first.marker);
            }
            finally
            {
                Undo.ClearUndo(first); Undo.ClearUndo(second);
                Object.DestroyImmediate(first); Object.DestroyImmediate(second);
            }
        }

        [Test]
        public void Schema_DiscoversNestedFieldsAndMultilineEditors_AndTracksVisibility()
        {
            var schema = new ComponentTableSchema();
            var value = new InspectorNestedComponent();
            var samples = new Dictionary<Type, IComponent> { [value.GetType()] = value };
            var before = ComponentEditBuffer.Serialize(value);
            Assert.IsTrue(schema.Refresh(samples));
            Assert.AreEqual(before, ComponentEditBuffer.Serialize(value), "Discovery must not change component data.");
            Assert.IsTrue(schema.Columns.Any(column => column.Path == "_notes" && column.Complex));
            Assert.IsTrue(schema.Columns.Any(column => column.Path == "_settings.transform.position"));
            var keys = schema.Columns.Select(column => column.Key).ToArray();
            Assert.IsTrue(schema.UpdateVisibility(keys));
            Assert.IsTrue(schema.IsFirstVisible(value.GetType(), keys[0]));
            Assert.IsFalse(schema.UpdateVisibility(keys.Reverse()));
            Assert.IsTrue(schema.UpdateVisibility(keys.Skip(1)));
            Assert.IsFalse(schema.IsFirstVisible(value.GetType(), keys[0]));
            Assert.IsTrue(schema.IsFirstVisible(value.GetType(), keys[1]));
            Assert.IsFalse(schema.Refresh(samples));
        }

        [Test]
        public void DataSource_SwitchesTypesAndTracksMissingAndReplacedSharedComponents()
        {
            var folderName = "TableDataTest_" + Guid.NewGuid().ToString("N");
            var folder = "Assets/" + folderName;
            AssetDatabase.CreateFolder("Assets", folderName);
            var weapon = ScriptableObject.CreateInstance<WeaponAsset>();
            var weaponSub = ScriptableObject.CreateInstance<WeaponAsset>();
            var basicSub = ScriptableObject.CreateInstance<ComponentsBasicAsset>();
            var basic = ScriptableObject.CreateInstance<ComponentsBasicAsset>();
            var source = ScriptableObject.CreateInstance<ComponentsAsset>();
            try
            {
                AssetDatabase.CreateAsset(weapon, folder + "/Weapon.asset");
                weaponSub.name = "Weapon sub"; AssetDatabase.AddObjectToAsset(weaponSub, weapon);
                basicSub.name = "Basic sub"; AssetDatabase.AddObjectToAsset(basicSub, weapon);
                AssetDatabase.CreateAsset(basic, folder + "/Basic.asset");
                source.Container.Add<Cost>().Amount = 20;
                AssetDatabase.CreateAsset(source, folder + "/Shared.asset");
                var data = new ComponentTableDataSource();
                var required = new HashSet<Type> { typeof(Cost) };
                Comparison<Object> compare = (a, b) => StringComparer.Ordinal.Compare(a.name, b.name);
                data.Refresh(typeof(WeaponAsset), "_componentsContainer", true, true, required, compare);
                Assert.Contains(weapon, data.Assets.ToList()); Assert.Contains(weaponSub, data.Assets.ToList());
                Assert.IsFalse(data.Assets.Contains(basicSub));
                Assert.IsTrue(data.MissingRequired[weapon].Contains(typeof(Cost)));
                Assert.IsNull(data.GetRaw(weapon, typeof(Cost), "_componentsContainer"));

                ComponentEditorOperations.FromAsset(new Object[] { weapon }, "_componentsContainer", typeof(Cost), source, true);
                var snapshot = data.Refresh(typeof(WeaponAsset), "_componentsContainer", false, true, required, compare);
                Assert.IsTrue(snapshot.Changed.Contains(weapon));
                Assert.IsEmpty(data.MissingRequired[weapon]);
                Assert.IsInstanceOf<SharedComponentReference>(data.GetRaw(weapon, typeof(Cost), "_componentsContainer"));
                source.Container.Remove<Cost>(); source.Container.Add<Cost>().Amount = 5;
                data.InvalidateRow(weapon);
                Assert.AreEqual(5, ((Cost)ComponentsContainer.Resolve(data.GetRaw(weapon, typeof(Cost), "_componentsContainer"))).Amount);
                source.Container.Remove<Cost>();
                snapshot = data.Refresh(typeof(WeaponAsset), "_componentsContainer", false, true, required, compare);
                Assert.IsTrue(snapshot.Changed.Contains(weapon));
                Assert.IsTrue(data.MissingRequired[weapon].Contains(typeof(Cost)));

                // A type switch must discover its own rows even without an explicit rescan.
                data.Refresh(typeof(ComponentsBasicAsset), "_componentsContainer", false, false, required, compare);
                Assert.Contains(basic, data.Assets.ToList());
                Assert.IsFalse(data.Assets.Contains(weapon)); Assert.IsFalse(data.Assets.Contains(weaponSub));
                data.Refresh(null, "_componentsContainer", false, false, required, compare);
                Assert.IsEmpty(data.Assets); Assert.IsEmpty(data.MissingRequired);
            }
            finally
            {
                Undo.ClearUndo(weapon); Undo.ClearUndo(weaponSub); Undo.ClearUndo(basicSub); Undo.ClearUndo(basic); Undo.ClearUndo(source);
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void SharedEditingSessions_UseOneBuffer_StayLiveUntilLastLease_AndSupportUndo()
        {
            var owner = ScriptableObject.CreateInstance<TableAlternateContainerAsset>();
            owner.values.Add<Cost>().Amount = 10;
            var before = Resources.FindObjectsOfTypeAll<ComponentEditBuffer>().Length;
            var sessions = new ComponentTableEditSessions();
            try
            {
                var first = sessions.Acquire(owner, "values", typeof(Cost));
                var second = sessions.Acquire(owner, "values", typeof(Cost));
                Assert.AreEqual(before + 1, Resources.FindObjectsOfTypeAll<ComponentEditBuffer>().Length);
                var field = first.Session.Property.FindPropertyRelative("_amount");
                field.intValue = 42; first.Session.Commit(field.propertyPath);
                Assert.AreEqual(42, second.Session.Property.FindPropertyRelative("_amount").intValue);
                Assert.IsTrue(owner.values.TryGet(out Cost cost)); Assert.AreEqual(42, cost.Amount);
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); sessions.Sync();
                Assert.AreEqual(10, second.Session.Property.FindPropertyRelative("_amount").intValue);
                first.Dispose(); first.Dispose();
                Assert.AreEqual(before + 1, Resources.FindObjectsOfTypeAll<ComponentEditBuffer>().Length);
                Assert.AreEqual(10, second.Session.Property.FindPropertyRelative("_amount").intValue);
                second.Dispose();
                Assert.AreEqual(before, Resources.FindObjectsOfTypeAll<ComponentEditBuffer>().Length);
            }
            finally { sessions.Dispose(); Undo.ClearUndo(owner); Object.DestroyImmediate(owner); }
        }
    }
}
