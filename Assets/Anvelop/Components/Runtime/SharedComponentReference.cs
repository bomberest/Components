using System;
using UnityEngine;

namespace Anvelop.Components
{
    /// <summary>References a directly owned component. Reference chains are intentionally unsupported.</summary>
    [Serializable]
    public sealed class SharedComponentReference : IComponent
    {
        [SerializeField] private ComponentsAsset _source;
        [SerializeField] private string _typeName;
        public ComponentsAsset Source => _source;
        public Type ComponentType => string.IsNullOrEmpty(_typeName) ? null : Type.GetType(_typeName, false);
        public IComponent Value => _source == null ? null : _source.Container.FindLocal(ComponentType);

        public SharedComponentReference(ComponentsAsset source, Type type)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (!ComponentsContainer.IsSupportedType(type)) throw new ArgumentException("Choose a supported component type.", nameof(type));
            if (source.Container.FindLocal(type) == null)
                throw new ArgumentException("The source must directly own this component; reference chains are not supported.");
            _source = source;
            _typeName = type.AssemblyQualifiedName;
        }
    }
}
