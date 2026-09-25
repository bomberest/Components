using System;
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
}