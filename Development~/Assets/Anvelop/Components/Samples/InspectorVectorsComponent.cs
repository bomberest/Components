using System;
using UnityEngine;

namespace Anvelop.Components.Samples
{
    [Serializable]
    public sealed class InspectorVectorsComponent : IComponent, IComponentGroup, IComponentOrder
    {
        [SerializeField] private Vector2 _vector2 = new Vector2(1.25f, -2.5f);
        [SerializeField] private Vector3 _vector3 = new Vector3(10, 20, 30);
        [SerializeField] private Vector4 _vector4 = new Vector4(1, 2, 3, 4);
        [SerializeField] private Vector2Int _vector2Int = new Vector2Int(4, 8);
        [SerializeField] private Vector3Int _vector3Int = new Vector3Int(-1, 2, 16);

        public string Group => "Inspector preview";
        public int Order => 10;
    }
}
