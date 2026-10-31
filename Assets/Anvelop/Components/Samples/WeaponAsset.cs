using UnityEngine;
using UnityEngine.Serialization;

namespace Anvelop.Components.Samples
{
    [CreateAssetMenu(fileName = "Weapon", menuName = "Anvelop/Components/Samples/Weapon")]
    public sealed class WeaponAsset : ScriptableObject
    {
        [FormerlySerializedAs("_components")]
        [SerializeField]
        private ComponentsContainer _componentsContainer = new ComponentsContainer();

        public IComponents ComponentsContainer => _componentsContainer;

        private void Test()
        {
            if (ComponentsContainer.TryGet(out Cost component))
            {
                var cost = component.Amount;
            }
        }
    }
}