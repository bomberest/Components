using UnityEngine;
using UnityEngine.Serialization;

namespace Anvelop.Components.Samples
{
    public sealed class WeaponBehaviour : MonoBehaviour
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