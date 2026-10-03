using System;
using global::Zenject;

namespace Anvelop.Components.Zenject
{
    public static class ComponentInjectionExtensions
    {
        /// <summary>
        /// Injects existing IInjectableComponent instances using this container.
        /// Does not create, register or take ownership of the components.
        /// </summary>
        public static void InjectComponents(this DiContainer container, Components components)
        {
            if (container == null)
                throw new ArgumentNullException(nameof(container));
            if (components == null)
                throw new ArgumentNullException(nameof(components));

            components.Inject(component => container.Inject(component));
        }
    }
}
