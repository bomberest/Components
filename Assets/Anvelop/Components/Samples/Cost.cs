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
}