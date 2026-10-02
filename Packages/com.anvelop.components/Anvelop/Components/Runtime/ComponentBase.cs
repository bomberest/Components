using System;

namespace Anvelop.Components
{
    public interface IComponent
    {
    }

    public static class ComponentGroup
    {
        public const string Default = "";
    }

    [Serializable]
    public abstract class ComponentBase : IComponent, IComponentGroup
    {
        public virtual string Group => ComponentGroup.Default;
    }
}