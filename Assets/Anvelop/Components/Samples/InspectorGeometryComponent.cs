using System;
using UnityEngine;

namespace Anvelop.Components.Samples
{
    [Serializable]
    public sealed class InspectorGeometryComponent : IComponent, IComponentGroup, IComponentOrder
    {
        [SerializeField] private Rect _rect = new Rect(10, 20, 160, 90);
        [SerializeField] private RectInt _rectInt = new RectInt(2, 4, 32, 16);
        [SerializeField] private Bounds _bounds = new Bounds(new Vector3(1, 2, 3), new Vector3(4, 6, 8));
        [SerializeField] private BoundsInt _boundsInt = new BoundsInt(new Vector3Int(1, 2, 3), new Vector3Int(4, 6, 8));

        public string Group => "Inspector preview";
        public int Order => 20;
    }
}
