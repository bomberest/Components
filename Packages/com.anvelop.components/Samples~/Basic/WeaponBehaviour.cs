using UnityEngine;

namespace Anvelop.Components.Samples
{
    public sealed class WeaponBehaviour : MonoBehaviour
    {
        [SerializeField]
        private Components _components = new Components();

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