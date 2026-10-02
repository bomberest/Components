using System;
using UnityEngine;

namespace Anvelop.Components.Samples
{
    [Serializable]
    public sealed class IconComponent : IComponent, IComponentGroup
    {
        [SerializeField]
        private Sprite _sprite;

        public Sprite Sprite
        {
            get => _sprite;
            set => _sprite = value;
        }

        public string Group => "Icons";
    }
}