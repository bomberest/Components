using System;
using UnityEngine;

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