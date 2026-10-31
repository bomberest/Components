using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    internal static class ComponentClipboardActions
    {
        internal static void Attach(VisualElement element, Object[] owners, string path, VisualElement feedbackRoot, Type type = null)
        {
            element.AddManipulator(new ContextualMenuManipulator(evt =>
            {
                AppendMenu(evt.menu, owners, path, type, message =>
                {
                    var feedback = feedbackRoot.Q<HelpBox>("componentClipboardFeedback");
                    if (feedback == null)
                    {
                        feedback = new HelpBox("", HelpBoxMessageType.Info) { name = "componentClipboardFeedback" };
                        feedbackRoot.Add(feedback);
                    }
                    feedback.text = message;
                });
                evt.StopPropagation();
            }));
        }

        private static ComponentTableClipboard Capture(Object[] owners, string path, Type type)
        {
            ComponentTableClipboard payload = null;
            foreach (var owner in owners.Where(owner => owner != null).Distinct())
            {
                using (var serialized = new SerializedObject(owner))
                {
                    var container = ComponentRequirementsValidator.FindContainer(serialized, path);
                    if (container == null || ComponentEditorOperations.Find(container, type) == null) continue;
                }
                var candidate = ComponentTableClipboard.Capture(owner, path, type);
                if (payload != null && payload.snapshot != candidate.snapshot)
                    throw new InvalidOperationException("The selected objects have different component values. Select one object to copy this component.");
                payload = candidate;
            }
            return payload ?? throw new InvalidOperationException("The component or its shared source is missing.");
        }

        private static bool CanCopy(Object[] owners, string path, Type type)
        {
            try { return Capture(owners, path, type) != null; }
            catch (InvalidOperationException) { return false; }
        }

        private static bool CanPaste(Object[] owners, string path, Type type)
        {
            var payload = ComponentTableClipboard.Decode(EditorGUIUtility.systemCopyBuffer);
            if (payload?.Type == null || !ComponentsContainer.IsSupportedType(payload.Type) || type != null && payload.Type != type
                || owners.Length == 0) return false;
            foreach (var owner in owners)
            {
                if (!ComponentRequirementsValidator.CanEdit(owner)) return false;
                using (var serialized = new SerializedObject(owner))
                    if (ComponentRequirementsValidator.FindContainer(serialized, path) == null) return false;
            }
            return true;
        }

        internal static void AppendMenu(DropdownMenu menu, Object[] owners, string path, Type type, Action<string> report)
        {
            if (menu.MenuItems().Count > 0) menu.AppendSeparator();
            DropdownMenuAction.Status Status(bool enabled) => enabled ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled;
            if (type != null)
                menu.AppendAction("Copy component", _ =>
                {
                    try
                    {
                        EditorGUIUtility.systemCopyBuffer = Capture(owners, path, type).Encode();
                        report("Copied " + ObjectNames.NicifyVariableName(type.Name) + ". Paste it through the Components header menu.");
                    }
                    catch (InvalidOperationException error) { report(error.Message); }
                }, _ => Status(CanCopy(owners, path, type)));
            void Paste(bool local)
            {
                var payload = ComponentTableClipboard.Decode(EditorGUIUtility.systemCopyBuffer);
                if (payload?.Type == null) { report("Copy a component first."); return; }
                var error = payload.Paste(owners, path, type ?? payload.Type, !local && payload.shared);
                report(error ?? "Pasted " + ObjectNames.NicifyVariableName(payload.Type.Name) + ". Undo is available.");
            }
            menu.AppendAction(type == null ? "Paste component" : "Paste component values", _ => Paste(false), _ => Status(CanPaste(owners, path, type)));
            if (ComponentTableClipboard.Decode(EditorGUIUtility.systemCopyBuffer)?.shared == true)
                menu.AppendAction("Paste as local copy", _ => Paste(true), _ => Status(CanPaste(owners, path, type)));
        }

        internal static void IMGUIContext(Rect rect, Object[] owners, string path, Type type = null)
        {
            if (Event.current.type != EventType.ContextClick || !rect.Contains(Event.current.mousePosition)) return;
            var actions = new DropdownMenu();
            AppendMenu(actions, owners, path, type, message => EditorUtility.DisplayDialog("Component clipboard", message, "OK"));
            var menu = new GenericMenu();
            foreach (var action in actions.MenuItems().OfType<DropdownMenuAction>())
            {
                action.UpdateActionStatus(null);
                if (action.status == DropdownMenuAction.Status.Disabled) menu.AddDisabledItem(new GUIContent(action.name));
                else menu.AddItem(new GUIContent(action.name), false, action.Execute);
            }
            menu.ShowAsContext();
            Event.current.Use();
        }
    }
}
