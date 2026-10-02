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

    public sealed class ComponentAssetInspectorTests
    {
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
