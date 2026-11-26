using UnityEngine;

namespace Anvelop.Components.Samples
{
    [CreateAssetMenu(fileName = "Basic", menuName = "Anvelop/Components/Basic")]
    public sealed class ComponentsBasicAsset : ScriptableObject, IComponentsProvider
    {
        [SerializeField]
        private ComponentsContainer _components = new();

        public IComponents Components => _components;
    }
}