using System;
using UnityEngine;

namespace Anvelop.Components.Samples
{
    [Serializable]
    public struct InspectorPreviewTransform
    {
        public Vector3 position;
        public Vector3 rotation;
        public Vector3 scale;
    }

    [Serializable]
    public sealed class InspectorPreviewSettings
    {
        public string name = "Spawn point";
        public bool enabled = true;
        public InspectorPreviewTransform transform = new InspectorPreviewTransform
        {
            position = new Vector3(1, 2, 3),
            rotation = new Vector3(0, 45, 0),
            scale = Vector3.one
        };
        public Bounds area = new Bounds(Vector3.zero, new Vector3(10, 5, 10));
    }

    [Serializable]
    public sealed class InspectorNestedComponent : IComponent, IComponentGroup, IComponentOrder
    {
        [SerializeField] private InspectorPreviewSettings _settings = new InspectorPreviewSettings();
        [SerializeField, TextArea(2, 4)] private string _notes = "Expand Settings and Transform.\nCheck labels and inputs at different Inspector widths.";

        public string Group => "Inspector preview";
        public int Order => 40;
    }
}
