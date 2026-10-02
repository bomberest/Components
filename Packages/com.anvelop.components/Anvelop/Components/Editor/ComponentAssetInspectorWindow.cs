using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    // A serialized selection snapshot: no dependency on the native Inspector's private lock API.
    internal sealed class ComponentAssetInspectorWindow : EditorWindow
    {
        [SerializeField] private Object[] _targets = Array.Empty<Object>();
        private readonly List<UnityEditor.Editor> _editors = new List<UnityEditor.Editor>();

        internal IReadOnlyList<Object> Targets => _targets;
        internal IReadOnlyList<UnityEditor.Editor> Editors => _editors;

        internal static ComponentAssetInspectorWindow Open(IEnumerable<Object> targets)
        {
            var snapshot = targets.Where(target => target != null).Distinct().ToArray();
            if (snapshot.Length == 0) return null;
            var window = CreateInstance<ComponentAssetInspectorWindow>();
            window._targets = snapshot;
            window.minSize = new Vector2(280, 200);
            window.Show();
            window.Focus();
            return window;
        }

        private void OnEnable()
        {
            EditorApplication.projectChanged += ProjectChanged;
            Undo.undoRedoPerformed += Repaint;
        }

        private void OnDisable()
        {
            EditorApplication.projectChanged -= ProjectChanged;
            Undo.undoRedoPerformed -= Repaint;
            ReleaseEditors();
        }

        public void CreateGUI()
        {
            ReleaseEditors();
            _targets = _targets.Where(target => target != null).Distinct().ToArray();
            titleContent = new GUIContent(_targets.Length == 1 ? _targets[0].name + " · Inspector" : "Selection Inspector");
            var toolbar = new Toolbar();
            toolbar.Add(new Label(_targets.Length == 1 ? "1 asset" : $"{_targets.Length} assets"));
            var locked = new Label("Locked to this selection");
            locked.style.marginLeft = StyleKeyword.Auto;
            toolbar.Add(locked);
            rootVisualElement.Add(toolbar);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexGrow = 1;
            rootVisualElement.Add(scroll);
            if (_targets.Length == 0)
            {
                scroll.Add(new HelpBox("These assets no longer exist. Open another asset from the table.", HelpBoxMessageType.Info));
                return;
            }
            // CreateEditor requires matching types. Custom editors without multi-edit support
            // get individual inspectors so every selected asset remains editable.
            foreach (var group in _targets.GroupBy(target => target.GetType()))
            {
                var targets = group.ToArray();
                // Resolve the single-object editor first: Unity may otherwise replace an
                // unsupported custom editor with its default editor for a multi-selection.
                var editor = UnityEditor.Editor.CreateEditor(targets[0]);
                if (targets.Length > 1 && editor != null
                    && Attribute.IsDefined(editor.GetType(), typeof(CustomEditor), true)
                    && !Attribute.IsDefined(editor.GetType(), typeof(CanEditMultipleObjects), false))
                {
                    AddInspector(scroll, editor);
                    foreach (var target in targets.Skip(1)) AddInspector(scroll, UnityEditor.Editor.CreateEditor(target));
                }
                else
                {
                    if (targets.Length > 1)
                    {
                        if (editor != null) DestroyImmediate(editor);
                        editor = UnityEditor.Editor.CreateEditor(targets);
                    }
                    AddInspector(scroll, editor);
                }
            }
        }

        private void AddInspector(VisualElement parent, UnityEditor.Editor editor)
        {
            if (editor == null) return;
            _editors.Add(editor);
            parent.Add(new IMGUIContainer(() => { if (editor != null) editor.DrawHeader(); }));
            parent.Add(new InspectorElement(editor));
        }

        private void ProjectChanged()
        {
            if (_targets.Any(target => target == null)) CreateGUI();
            else
            {
                if (_targets.Length == 1) titleContent.text = _targets[0].name + " · Inspector";
                Repaint();
            }
        }

        private void ReleaseEditors()
        {
            // Detach bound controls before destroying the editors they reference.
            rootVisualElement.Clear();
            foreach (var editor in _editors) if (editor != null) DestroyImmediate(editor);
            _editors.Clear();
        }
    }
}
