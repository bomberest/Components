using System;
using UnityEngine;

namespace Anvelop.Components.Samples
{
    [Serializable]
    public sealed class BulletPrefabComponent : IComponent
    {
        [SerializeField]
        private GameObject _prefab;

        public GameObject Prefab
        {
            get => _prefab;
            set => _prefab = value;
        }
    }
}