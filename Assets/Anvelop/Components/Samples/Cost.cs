using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace Anvelop.Components.Samples
{
    [Serializable]
    public sealed class Cost : IComponent, IComponentOrder
    {
        [SerializeField, Min(0)]
        private int _amount;
        public int Amount
        {
            get => _amount;
            set => _amount = Mathf.Max(0, value);
        }
        int IComponentOrder.Order => 10;
    }

    [Serializable]
    public sealed class Power : IComponent, IComponentOrder
    {
        [FormerlySerializedAs("_amount")]
        [SerializeField, Min(0)]
        private int _min;
        public int Min
        {
            get => _min;
            set => _min = Mathf.Max(0, value);
        }

        [SerializeField, Min(0)]
        private int _max;
        public int Max
        {
            get => _max;
            set => _max = Mathf.Max(0, value);
        }

        int IComponentOrder.Order => 10;
    }

    [Serializable]
    public sealed class Ammo : IComponent, IComponentOrder
    {
        [SerializeField, Min(0)]
        private int _amount;
        public int Amount
        {
            get => _amount;
            set => _amount = Mathf.Max(0, value);
        }
        int IComponentOrder.Order => 10;
    }

    [Serializable]
    public sealed class Speed : IComponent, IComponentOrder
    {
        [SerializeField, Min(0)]
        private int _amount;
        public int Amount
        {
            get => _amount;
            set => _amount = Mathf.Max(0, value);
        }
        int IComponentOrder.Order => 10;
    }
}