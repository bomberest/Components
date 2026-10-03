using UnityEngine;

namespace Anvelop.Components.Samples
{
    [CreateAssetMenu(fileName = "Weapon", menuName = "Anvelop/Components/Samples/Weapon")]
    public sealed class WeaponAsset : ScriptableObject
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