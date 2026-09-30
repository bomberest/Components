using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        private static readonly Type NativeInspectorType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.InspectorWindow");
        private static readonly MethodInfo LockNativeInspector = NativeInspectorType?.GetMethod("SetObjectsLocked",
            BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(List<Object>) }, null);
        private static readonly MethodInfo SaveNativeInspectorLock = NativeInspectorType?.GetMethod("PrepareLockedObjectsForSerialization",
            BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly PropertyInfo NativeInspectorTracker = NativeInspectorType?.GetProperty("tracker",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        internal void BuildAssetMenu(DropdownMenu menu, Object asset)
        {
            menu.AppendAction("Open in New Inspector", _ => OpenAssetInNewInspector(asset),
                _ => asset != null && LockNativeInspector != null && NativeInspectorTracker != null && SaveNativeInspectorLock != null
                    ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        }

        private EditorWindow OpenAssetInNewInspector(Object asset)
        {
            if (asset == null) return null;
            var targets = _selected.Where(selected => selected != null).Distinct().ToList();
            if (targets.Count <= 1) targets = new List<Object> { asset };
            var inspector = (EditorWindow)ScriptableObject.CreateInstance(NativeInspectorType);
            try
            {
                inspector.Show();
                LockNativeInspector.Invoke(inspector, new object[] { targets });
                ((ActiveEditorTracker)NativeInspectorTracker.GetValue(inspector)).ForceRebuild();
                SaveNativeInspectorLock.Invoke(inspector, null);
                inspector.Repaint(); inspector.Focus();
                return inspector;
            }
            catch
            {
                inspector.Close();
                throw;
            }
        }
    }
}
