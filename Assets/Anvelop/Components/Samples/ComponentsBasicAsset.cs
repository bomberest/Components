using UnityEngine;
using UnityEngine.Serialization;

namespace Anvelop.Components.Samples
{
    [CreateAssetMenu(fileName = "Basic", menuName = "Anvelop/Components/Basic")]
    public sealed class ComponentsBasicAsset : ScriptableObject, IComponentsProvider
    {
        [FormerlySerializedAs("_components")]
        [SerializeField]
        private ComponentsContainer _componentsContainer = new();

        public IComponents Components => _componentsContainer;
    }
}