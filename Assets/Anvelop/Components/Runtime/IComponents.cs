using System.Collections.Generic;

namespace Anvelop.Components
{
    public interface IComponentsProvider
    {
        IComponents Components { get; }
    }

    public interface IComponents
    {
        int Count { get; }
        IReadOnlyList<IComponent> Components { get; }
        bool TryGet<T>(out T component) where T : class, IComponent;
        bool Has<T>() where T : class, IComponent;
        T Add<T>() where T : class, IComponent, new();
        T Add<T>(T component) where T : class, IComponent;
        bool Remove<T>() where T : class, IComponent;
        void Sort();
    }
}