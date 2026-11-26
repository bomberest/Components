using System;
using System.Collections.Generic;
using UnityEngine;

namespace Anvelop.Components.Samples
{
    [Serializable]
    public sealed class ColorComponent : IComponent
    {
        [SerializeField]
        private Color _color;

        public Color Color
        {
            get => _color;
            set => _color = value;
        }
    }
    
    [Serializable]
    public sealed class Vector3Component : IComponent
    {
        [SerializeField]
        private Vector3 _vector3;

        public Vector3 Color
        {
            get => _vector3;
            set => _vector3 = value;
        }
    }
    
    [Serializable]
    public sealed class ListVector3Component : IComponent
    {
        [SerializeField]
        private List<Vector3> _value;

        public List<Vector3> Color
        {
            get => _value;
            set => _value = value;
        }
    }
}