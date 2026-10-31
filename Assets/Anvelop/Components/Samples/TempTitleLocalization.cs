using System;
using UnityEngine;

namespace Anvelop.Components.Samples
{
    [Serializable]
    public sealed class TempTitleLocalization : ComponentBase, IComponentOrder
    {
        [SerializeField]
        private string _value;

        public string Value
        {
            get => _value;
            set => _value = value;
        }

        public override string Group => "Localization";
        int IComponentOrder.Order => -10;
    }
}
