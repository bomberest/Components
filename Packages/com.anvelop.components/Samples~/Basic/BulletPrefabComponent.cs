using System;
using UnityEngine;

namespace Anvelop.Components.Samples
{
    [Serializable]
    public sealed class BulletPrefabComponent : IComponent, IComponentGroup
    {
        [SerializeField]
        private GameObject _prefab;

        public GameObject Prefab
        {
            get => _prefab;
            set => _prefab = value;
        }

        public string Group => "Gun";
    }
}