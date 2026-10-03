using System;

namespace Anvelop.Components
{
    public sealed partial class Components
    {
        /// <summary>
        /// Injects the current injectable components in sorted order using the supplied container callback.
        /// Each call injects again; components added by a callback are included only on the next call.
        /// </summary>
        public void Inject(Action<object> inject)
        {
            if (inject == null)
                throw new ArgumentNullException(nameof(inject));

            EnsureSorted();
            // Injection methods can change the collection. Finish the original snapshot exactly once.
            var snapshot = new IComponent[Count];
            for (var i = 0; i < snapshot.Length; i++) snapshot[i] = Items[i];
            foreach (var component in snapshot)
                if (component is IInjectableComponent)
                    inject(component);
        }

#if ANVELOP_COMPONENTS_ZENJECT
        [Zenject.Inject]
        [UnityEngine.Scripting.Preserve]
        private void InjectZenject(Zenject.DiContainer container)
        {
            Inject(component => container.Inject(component));
        }
#endif

#if ANVELOP_COMPONENTS_VCONTAINER
        [VContainer.Inject]
        [UnityEngine.Scripting.Preserve]
        private void InjectVContainer(VContainer.IObjectResolver container)
        {
            Inject(container.Inject);
        }
#endif
    }
}
