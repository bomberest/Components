using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using Container = Anvelop.Components.Components;

namespace Anvelop.Components.Editor
{
#if UNITY_6000_6_OR_NEWER
    // TypeCache results remain valid until the next code reload.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static class ComponentEditorOperations
    {
        internal static bool ConfirmRemoval(string name, UnityEngine.Object owner, bool requirement = false)
        {
            var kind = requirement ? "requirement" : "component";
            return EditorUtility.DisplayDialog($"Remove {kind}",
                $"Remove {kind} '{name}' from '{owner.name}'?\n\nYou can undo this change.",
                "Remove", "Cancel");
        }

        private static Type[] _types;

        internal static IReadOnlyList<Type> Types => _types ?? (_types = TypeCache.GetTypesDerivedFrom<IComponent>()
            .Where(type => Container.IsSupportedType(type) && type.GetConstructor(Type.EmptyTypes) != null
                && !IsEditorOnly(type))
            .OrderBy(type => type.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(type => type.FullName, StringComparer.Ordinal).ToArray());

        private static bool IsEditorOnly(Type type)
        {
            // Editor-only components cannot survive loading the asset in a player.
            return !UnityEditor.Compilation.CompilationPipeline.GetAssemblies(UnityEditor.Compilation.AssembliesType.Player)
                .Any(assembly => assembly.name == type.Assembly.GetName().Name);
        }

        internal static SerializedProperty List(SerializedProperty container) => container.FindPropertyRelative("_components");

        internal static bool Contains(SerializedProperty list, Type type)
        {
            for (var i = 0; i < list.arraySize; i++)
                if (Container.ComponentType(list.GetArrayElementAtIndex(i).managedReferenceValue as IComponent) == type)
                    return true;
            return false;
        }

        internal static void Add(SerializedProperty container, Type type)
        {
            if (container.serializedObject.isEditingMultipleObjects)
            {
                container.serializedObject.ApplyModifiedProperties();
                Add(container.serializedObject.targetObjects, container.propertyPath, type);
                container.serializedObject.Update();
                return;
            }
            var list = List(container);
            var element = Find(container, type);
            if (element != null && !(element.managedReferenceValue is SharedComponentReference broken && broken.Value == null)) return;
            var instance = ComponentDefaults.instance.Create(type, container.serializedObject.targetObject);
            if (element == null)
            {
                var index = list.arraySize;
                list.arraySize++;
                element = list.GetArrayElementAtIndex(index);
            }
            element.managedReferenceValue = instance;
            element.isExpanded = true;
            // Apply first: managedReferenceValue reads the live object, not pending child edits.
            container.serializedObject.ApplyModifiedProperties();
            Sort(List(container));
            container.serializedObject.ApplyModifiedProperties();
        }

        internal static void Add(UnityEngine.Object[] owners, string path, Type type) =>
            Edit(owners, path, $"Add {type.Name}", container => Add(container, type));

        internal static void FromAsset(UnityEngine.Object[] owners, string path, Type type, ComponentsAsset source, bool shared, bool replace = false)
        {
            if (source == null || source.Container.FindLocal(type) == null)
                throw new InvalidOperationException("Choose an asset that directly owns this component. Reference chains are not supported.");
            if (shared && owners.Contains(source)) throw new InvalidOperationException("An asset cannot reference itself.");
            var json = ComponentEditBuffer.Serialize(source.Container.FindLocal(type));
            Edit(owners, path, shared ? $"Reference {type.Name}" : $"Copy {type.Name}", container =>
            {
                var element = Find(container, type);
                if (element != null && !replace) return;
                if (element == null)
                {
                    var list = List(container);
                    list.arraySize++;
                    element = list.GetArrayElementAtIndex(list.arraySize - 1);
                }
                element.managedReferenceValue = shared ? (IComponent)new SharedComponentReference(source, type) : ComponentEditBuffer.Clone(json);
                element.isExpanded = true;
                container.serializedObject.ApplyModifiedProperties();
                Sort(List(container));
                container.serializedObject.ApplyModifiedProperties();
            });
        }

        internal static void MakeLocal(UnityEngine.Object[] owners, string path, Type type)
        {
            Edit(owners, path, $"Make {type.Name} local", container =>
            {
                var element = Find(container, type);
                if (!(element?.managedReferenceValue is SharedComponentReference reference) || reference.Value == null) return;
                element.managedReferenceValue = ComponentEditBuffer.Clone(ComponentEditBuffer.Serialize(reference.Value));
                container.serializedObject.ApplyModifiedProperties();
            });
        }

        internal static void Remove(UnityEngine.Object[] owners, string path, Type type) =>
            Edit(owners, path, $"Remove {type.Name}", container =>
            {
                var list = List(container);
                for (var i = list.arraySize - 1; i >= 0; i--)
                    if (Container.ComponentType(list.GetArrayElementAtIndex(i).managedReferenceValue as IComponent) == type)
                        list.DeleteArrayElementAtIndex(i);
                container.serializedObject.ApplyModifiedProperties();
            });

        internal static void Edit(UnityEngine.Object[] owners, string path, string name, Action<SerializedProperty> edit, bool newUndoGroup = true)
        {
            ComponentEditingService.Execute(name, () =>
            {
                foreach (var owner in owners)
                {
                    if (!ComponentRequirementsValidator.CanEdit(owner)) continue;
                    using (var serialized = new SerializedObject(owner))
                    {
                        var container = ComponentRequirementsValidator.FindContainer(serialized, path);
                        if (container != null) edit(container);
                    }
                }
            }, newUndoGroup);
        }

        internal static SerializedProperty Find(SerializedProperty container, Type type)
        {
            var list = List(container);
            for (var i = 0; i < list.arraySize; i++)
            {
                var element = list.GetArrayElementAtIndex(i);
                if (Container.ComponentType(element.managedReferenceValue as IComponent) == type) return element;
            }
            return null;
        }

        internal static bool ConfirmRemoval(string name, int count) => EditorUtility.DisplayDialog("Remove component",
            $"Remove component '{name}' from {count} selected objects?\n\nYou can undo this change.", "Remove", "Cancel");

        internal static bool Sort(SerializedProperty list)
        {
            var changed = false;
            for (var i = 1; i < list.arraySize; i++)
            {
                var value = list.GetArrayElementAtIndex(i).managedReferenceValue as IComponent;
                var target = i;
                while (target > 0 && ComponentOrderSettings.instance.CompareWithinGroups(value,
                    list.GetArrayElementAtIndex(target - 1).managedReferenceValue as IComponent) < 0)
                    target--;
                if (target == i) continue;
                list.MoveArrayElement(i, target);
                changed = true;
            }
            return changed;
        }
    }
}
