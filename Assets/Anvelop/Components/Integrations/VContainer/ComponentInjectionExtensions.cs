using System;
using global::VContainer;

namespace Anvelop.Components.VContainer
{
    public static class ComponentInjectionExtensions
    {
        /// <summary>
        /// Injects existing IInjectableComponent instances using this resolver.
        /// Does not create, register or take ownership of the components.
        /// </summary>
        public static void InjectComponents(this IObjectResolver resolver, ComponentsContainer components)
        {
            if (resolver == null)
                throw new ArgumentNullException(nameof(resolver));
            if (components == null)
                throw new ArgumentNullException(nameof(components));

            components.Inject(resolver.Inject);
        }
    }
}
