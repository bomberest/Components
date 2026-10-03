using System.Collections;
using System.Linq;
using Anvelop.Components.Editor;
using Anvelop.Components.Samples;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Tests
{
    public sealed class InspectorTestAsset : ScriptableObject
    {
        public int amount;
    }

    public sealed class InspectorSingleEditAsset : ScriptableObject { public int amount; }

    [CustomEditor(typeof(InspectorSingleEditAsset))]
    public sealed class InspectorSingleEditAssetEditor : UnityEditor.Editor { }

    [System.Serializable]
    public sealed class InspectorCompositeComponent : IComponent
    {
        public Vector2 vector2 = Vector2.one;
        public Vector3 vector3 = Vector3.one;
        public Vector4 vector4 = Vector4.one;
        public Vector2Int vector2Int = Vector2Int.one;
        public Vector3Int vector3Int = Vector3Int.one;
        public Rect rect = new Rect(1, 2, 3, 4);
        public Bounds bounds = new Bounds(Vector3.one, Vector3.one);
        public Vector3[] vectors = { Vector3.one };
    }

    public sealed class ComponentAssetInspectorTests
    {
        [UnityTest]
        public IEnumerator ComponentCompositeFields_KeepAxisLabelsCompactAndInputsEditable()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Field layout requires graphics.");
            var asset = ScriptableObject.CreateInstance<ComponentsBasicAsset>();
            asset.Components.Add<InspectorCompositeComponent>();
            var window = ComponentAssetInspectorWindow.Open(new Object[] { asset });
            window.position = new Rect(80, 80, 640, 900);
            try
            {
                for (var frame = 0; frame < 20; frame++)
                {
                    foreach (var foldout in window.rootVisualElement.Query<Foldout>().ToList()) foldout.value = true;
                    yield return null;
                }
                var fields = window.rootVisualElement.Q(className: "acmp-fields");
                Assert.IsNotNull(fields);
                Assert.IsNotNull(fields.Q<Vector2Field>());
                Assert.IsNotNull(fields.Q<Vector3Field>());
                Assert.IsTrue(fields.Query<Foldout>().ToList().Any(foldout => foldout.text == "Vector 4"));
                Assert.IsNotNull(fields.Q<Vector2IntField>());
                Assert.IsNotNull(fields.Q<Vector3IntField>());
                Assert.IsNotNull(fields.Q<RectField>());
                Assert.IsNotNull(fields.Q<BoundsField>());
                Assert.GreaterOrEqual(fields.Query<Vector3Field>().ToList().Count, 3, "Includes bounds and array elements.");
                var axes = fields.Query<VisualElement>(className: "unity-composite-field__field").ToList()
                    .Where(field => field.Q<Label>(className: "unity-base-field__label") is Label label
                        && new[] { "X", "Y", "Z", "W" }.Contains(label.text)).ToList();
                Assert.IsNotEmpty(axes);
                foreach (var axis in axes)
                {
                    var label = axis.Q<Label>(className: "unity-base-field__label");
                    Assert.Less(label.resolvedStyle.width, 30, axis.name + " label");
                    var input = axis.Q("unity-text-input");
                    Assert.IsNotNull(input);
                    Assert.Greater(input.resolvedStyle.width, 24, axis.name + " input");
                }
                fields.Q<Vector3Field>().value = new Vector3(2, 3, 4);
                yield return null;
                Assert.IsTrue(asset.Components.TryGet<InspectorCompositeComponent>(out var component));
                Assert.AreEqual(new Vector3(2, 3, 4), component.vector3);
            }
            finally
            {
                window.Close(); Object.DestroyImmediate(asset);
            }
        }

        [UnityTest]
        public IEnumerator MultiEditing_UsesBoundFieldsAndSupportsUndo()
        {
            var first = ScriptableObject.CreateInstance<InspectorTestAsset>(); first.amount = 1;
            var second = ScriptableObject.CreateInstance<InspectorTestAsset>(); second.amount = 2;
            var window = ComponentAssetInspectorWindow.Open(new Object[] { first, second });
            try
            {
                for (var frame = 0; frame < 30 && window.rootVisualElement.Q<IntegerField>() == null; frame++) yield return null;
                var input = window.rootVisualElement.Q<IntegerField>();
                Assert.IsNotNull(input);
                Assert.IsTrue(input.showMixedValue);
                Undo.IncrementCurrentGroup();
                input.value = 37;
                yield return null;
                Assert.AreEqual(37, first.amount); Assert.AreEqual(37, second.amount);
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                yield return null;
                Assert.AreEqual(1, first.amount); Assert.AreEqual(2, second.amount);
                var editors = window.Editors.ToArray();
                window.Close();
                Assert.IsTrue(editors.All(editor => editor == null), "Owned editors are destroyed when the window closes.");
            }
            finally
            {
                if (window != null) window.Close();
                Object.DestroyImmediate(first); Object.DestroyImmediate(second);
            }
        }

        [UnityTest]
        public IEnumerator SelectionSnapshot_SurvivesSerializationAndGuiRebuild()
        {
            var asset = ScriptableObject.CreateInstance<WeaponAsset>();
            var other = ScriptableObject.CreateInstance<WeaponAsset>();
            var path = "Assets/InspectorSnapshot_" + System.Guid.NewGuid().ToString("N") + ".asset";
            AssetDatabase.CreateAsset(asset, path);
            var window = ComponentAssetInspectorWindow.Open(new Object[] { asset });
            ComponentAssetInspectorWindow restored = null;
            var previous = Selection.objects;
            try
            {
                yield return null;
                var json = EditorJsonUtility.ToJson(window);
                restored = ScriptableObject.CreateInstance<ComponentAssetInspectorWindow>();
                EditorJsonUtility.FromJsonOverwrite(json, restored);
                CollectionAssert.AreEqual(new[] { asset }, restored.Targets, json);
                restored.Show();
                Selection.activeObject = other;
                yield return null; yield return null;
                CollectionAssert.AreEqual(new[] { asset }, restored.Targets);
                Assert.AreSame(asset, restored.Editors.Single().target);
                restored.CreateGUI(); restored.CreateGUI();
                Assert.AreEqual(1, restored.Editors.Count);
                AssetDatabase.DeleteAsset(path);
                restored.CreateGUI();
                Assert.IsEmpty(restored.Targets); Assert.IsEmpty(restored.Editors);
                Assert.IsNotNull(restored.rootVisualElement.Q<HelpBox>());
            }
            finally
            {
                if (restored != null) restored.Close();
                window.Close(); Selection.objects = previous;
                AssetDatabase.DeleteAsset(path);
                Object.DestroyImmediate(other);
            }
        }

        [UnityTest]
        public IEnumerator MixedTypes_AndCustomEditorsWithoutMultiEditingRemainEditable()
        {
            var first = ScriptableObject.CreateInstance<InspectorSingleEditAsset>();
            var second = ScriptableObject.CreateInstance<InspectorSingleEditAsset>();
            var other = ScriptableObject.CreateInstance<InspectorTestAsset>();
            var window = ComponentAssetInspectorWindow.Open(new Object[] { first, second, other, first, null });
            try
            {
                yield return null; yield return null;
                Assert.AreEqual(3, window.Targets.Count);
                Assert.AreEqual(3, window.Editors.Count);
                CollectionAssert.AreEquivalent(new Object[] { first, second, other }, window.Editors.Select(editor => editor.target));
                Assert.IsTrue(window.Editors.All(editor => editor.targets.Length == 1));
            }
            finally
            {
                window.Close(); Object.DestroyImmediate(first); Object.DestroyImmediate(second); Object.DestroyImmediate(other);
            }
        }
    }
}
