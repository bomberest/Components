using UnityEngine;

namespace Anvelop.Components.Samples
{
    [CreateAssetMenu(fileName = "Weapon", menuName = "Anvelop/Components/Weapon")]
    public sealed class WeaponAsset : ScriptableObject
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