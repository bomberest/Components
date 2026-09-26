using UnityEngine;

namespace Anvelop.Components
{
    /// <summary>A reusable source of component defaults and shared component data.</summary>
    [CreateAssetMenu(fileName = "Components", menuName = "Anvelop/Components/Components Asset")]
    public sealed class ComponentsAsset : ScriptableObject, IComponentsProvider
    {
        [SerializeField] private Components _components = new Components();
        public Components Container => _components;
        public IComponents Components => _components;
    }
}
