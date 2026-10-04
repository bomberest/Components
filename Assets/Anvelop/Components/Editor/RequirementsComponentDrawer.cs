using System;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    [CustomPropertyDrawer(typeof(RequirementsComponent))]
    public sealed class RequirementsComponentDrawer : PropertyDrawer
    {
        private static ComponentRequirementsProfile Profile(SerializedProperty guid) =>
            AssetDatabase.LoadAssetAtPath<ComponentRequirementsProfile>(AssetDatabase.GUIDToAssetPath(guid.stringValue));

        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var root = new Foldout { text = "Requirements", value = property.isExpanded };
            root.RegisterValueChangedCallback(evt => { if (evt.target == root) property.isExpanded = evt.newValue; });
            var mode = new PropertyField(property.FindPropertyRelative("_mode"), "Requirements mode");
            root.Add(mode);
            var guid = property.FindPropertyRelative("_profileGuid");
            var profile = new ObjectField("Requirements profile")
            { name = "localRequirementsProfile", objectType = typeof(ComponentRequirementsProfile), allowSceneObjects = false };
            profile.tooltip = "Uses this profile's requirements and inherited requirements. Its target type is ignored. The link is stored as a GUID; profiles are not needed in player builds.";
            profile.AddToClassList(BaseField<UnityEngine.Object>.alignedFieldUssClassName);
            profile.RegisterValueChangedCallback(evt =>
            {
                var path = evt.newValue != null ? AssetDatabase.GetAssetPath(evt.newValue) : "";
                guid.stringValue = string.IsNullOrEmpty(path) ? "" : AssetDatabase.AssetPathToGUID(path);
                guid.serializedObject.ApplyModifiedProperties();
                using (var change = SerializedPropertyChangeEvent.GetPooled(guid))
                {
                    change.target = root;
                    root.SendEvent(change);
                }
            });
            root.Add(profile);
            void Refresh()
            {
                if (property.serializedObject.targetObject == null) return;
                property.serializedObject.UpdateIfRequiredOrScript();
                profile.SetValueWithoutNotify(Profile(guid));
                profile.showMixedValue = guid.hasMultipleDifferentValues;
                var selectedMode = (ComponentRequirementsMode)property.FindPropertyRelative("_mode").intValue;
                profile.SetEnabled(property.FindPropertyRelative("_mode").hasMultipleDifferentValues || ComponentRequirementsResolution.UsesLocal(selectedMode));
            }
            root.TrackSerializedObjectValue(property.serializedObject, _ => Refresh());
            root.RegisterCallback<AttachToPanelEvent>(_ => Refresh());
            Refresh();
            return root;
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            (EditorGUIUtility.singleLineHeight + 4) * (property.isExpanded ? 3 : 1);

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);
            position.height = EditorGUIUtility.singleLineHeight;
            property.isExpanded = EditorGUI.Foldout(position, property.isExpanded, label, true);
            if (property.isExpanded)
            {
                EditorGUI.indentLevel++;
                position.y += position.height + 4;
                var mode = property.FindPropertyRelative("_mode");
                EditorGUI.PropertyField(position, mode, new GUIContent("Requirements mode"));
                position.y += position.height + 4;
                var guid = property.FindPropertyRelative("_profileGuid");
                EditorGUI.showMixedValue = guid.hasMultipleDifferentValues;
                using (new EditorGUI.DisabledScope(!mode.hasMultipleDifferentValues && !ComponentRequirementsResolution.UsesLocal((ComponentRequirementsMode)mode.intValue)))
                {
                    EditorGUI.BeginChangeCheck();
                    var selected = EditorGUI.ObjectField(position, "Requirements profile", Profile(guid), typeof(ComponentRequirementsProfile), false);
                    if (EditorGUI.EndChangeCheck()) guid.stringValue = selected != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(selected)) : "";
                }
                EditorGUI.showMixedValue = false;
                EditorGUI.indentLevel--;
            }
            EditorGUI.EndProperty();
        }
    }
}
