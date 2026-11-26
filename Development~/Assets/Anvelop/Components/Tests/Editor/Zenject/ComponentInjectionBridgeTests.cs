using System;
using NUnit.Framework;
using Anvelop.Components.Zenject;


namespace Anvelop.Components.Tests.Zenject
{
    public sealed class ComponentInjectionBridgeTests
    {
        public sealed class Service { }
        public sealed class UnregisteredService { }

        [Serializable]
        public sealed class Injectable : IInjectableComponent
        {
            public Service Dependency;
            public int InjectionCount;

            [global::Zenject.Inject]
            public void Initialize(Service service)
            {
                Dependency = service;
                InjectionCount++;
            }
        }

        [Serializable]
        public sealed class Plain : IComponent
        {
            // Would fail if the bridge tried to inject an unmarked component.
            [global::Zenject.Inject] public UnregisteredService Dependency;
        }

        [Test]
        public void InjectComponents_InjectsExistingMarkedInstancesUsingTheSuppliedContainer()
        {
            var components = new ComponentsContainer();
            var injectable = components.Add<Injectable>();
            var plain = components.Add<Plain>();
            var firstService = new Service();
            var secondService = new Service();

            Inject(components, firstService);
            Assert.AreSame(firstService, injectable.Dependency);
            Inject(components, secondService);

            Assert.AreSame(secondService, injectable.Dependency);
            Assert.AreEqual(2, injectable.InjectionCount);
            Assert.IsNull(plain.Dependency);
            Assert.AreEqual(2, components.Count);
            Assert.IsTrue(components.TryGet<Injectable>(out var stored));
            Assert.AreSame(injectable, stored);
        }

        [Test]
        public void InjectComponents_RejectsNullContainer()
        {
            global::Zenject.DiContainer container = null;
            Assert.Throws<ArgumentNullException>(() => container.InjectComponents(new ComponentsContainer()));
        }

        private static void Inject(Components components, Service service)
        {
            var container = new global::Zenject.DiContainer();
            container.Bind<Service>().FromInstance(service);
            container.InjectComponents(components);
        }
    }
}
