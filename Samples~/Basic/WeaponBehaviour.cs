using UnityEngine;

namespace Anvelop.Components.Samples
{
    public sealed class WeaponBehaviour : MonoBehaviour
    {
        [SerializeField]
        private ComponentsContainer _components = new ComponentsContainer();

        public IComponents Components => _components;

        private void Test()
        {
            if (Components.TryGet(out Cost component))
            {
                var cost = component.Amount;
            }
        }
    }
}