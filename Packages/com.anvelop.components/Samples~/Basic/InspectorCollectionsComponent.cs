using System;
using System.Collections.Generic;
using UnityEngine;

namespace Anvelop.Components.Samples
{
    [Serializable]
    public sealed class InspectorCollectionsComponent : IComponent, IComponentGroup, IComponentOrder
    {
        [SerializeField] private Vector3[] _positions = { Vector3.zero, new Vector3(1, 2, 3), new Vector3(-10, 0, 5) };
        [SerializeField] private List<Vector2Int> _gridCells = new List<Vector2Int> { new Vector2Int(2, 3), new Vector2Int(4, 8) };
        [SerializeField] private List<Bounds> _areas = new List<Bounds>
        {
            new Bounds(Vector3.zero, Vector3.one),
            new Bounds(new Vector3(5, 0, 0), new Vector3(2, 4, 6))
        };
        [SerializeField] private List<InspectorPreviewSettings> _spawnPoints = new List<InspectorPreviewSettings>
        {
            new InspectorPreviewSettings(),
            new InspectorPreviewSettings { name = "Second spawn", enabled = false }
        };

        public string Group => "Inspector preview";
        public int Order => 50;
    }
}
