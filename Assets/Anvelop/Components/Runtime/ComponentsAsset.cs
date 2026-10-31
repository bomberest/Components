using UnityEngine;
using UnityEngine.Serialization;

namespace Anvelop.Components
{
    /// <summary>A reusable source of component defaults and shared component data.</summary>
    [CreateAssetMenu(fileName = "Components", menuName = "Anvelop/Components/Components Asset")]
    public sealed class ComponentsAsset : ScriptableObject, IComponentsProvider
    {
        [FormerlySerializedAs("_components")]
        [SerializeField] private ComponentsContainer _componentsContainer = new ComponentsContainer();
        public ComponentsContainer Container => _componentsContainer;
        public IComponents Components => _componentsContainer;
    }
}
