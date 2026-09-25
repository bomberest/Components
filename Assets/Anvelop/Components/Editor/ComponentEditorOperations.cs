using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using Container = Anvelop.Components.Components;

namespace Anvelop.Components.Editor
{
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
                if (list.GetArrayElementAtIndex(i).managedReferenceValue?.GetType() == type)
                    return true;
            return false;
        }

        internal static void Add(SerializedProperty container, Type type)
        {
            var list = List(container);
            if (Contains(list, type)) return;
            var instance = (IComponent)Activator.CreateInstance(type);
            var index = list.arraySize;
            list.arraySize++;
            list.GetArrayElementAtIndex(index).managedReferenceValue = instance;
            list.GetArrayElementAtIndex(index).isExpanded = true;
            // Apply first: managedReferenceValue reads the live object, not pending child edits.
            container.serializedObject.ApplyModifiedProperties();
            Sort(List(container));
            container.serializedObject.ApplyModifiedProperties();
        }

        internal static bool Sort(SerializedProperty list)
        {
            var changed = false;
            for (var i = 1; i < list.arraySize; i++)
            {
                var value = list.GetArrayElementAtIndex(i).managedReferenceValue as IComponent;
                var target = i;
                while (target > 0 && Container.Compare(value,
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
