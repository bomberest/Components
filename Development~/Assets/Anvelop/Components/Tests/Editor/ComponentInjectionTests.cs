using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Anvelop.Components.Tests
{
    public sealed class ComponentInjectionTests
    {
        [Serializable]
        public sealed class PlainComponent : IComponent { }

        [Serializable]
        public sealed class FirstComponent : IInjectableComponent, IComponentOrder
        {
            public int Order { get; set; }
        }

        [Serializable]
        public sealed class SecondComponent : IInjectableComponent, IComponentOrder
        {
            public int Order { get; set; }
        }

        [Serializable]
        public sealed class ThirdComponent : IInjectableComponent { }

        [Test]
        public void Inject_VisitsOnlyInjectableInstancesInSortedOrder()
        {
            var components = new ComponentsContainer();
            var first = components.Add(new FirstComponent { Order = 20 });
            var second = components.Add(new SecondComponent { Order = 10 });
            components.Add<PlainComponent>();
            var visited = new List<object>();

            components.Inject(visited.Add);

            CollectionAssert.AreEqual(new object[] { second, first }, visited);
        }

        [Test]
        public void Inject_EmptyCollectionDoesNotCallInjector()
        {
            new ComponentsContainer().Inject(_ => Assert.Fail("No component should be injected."));
        }

        [Test]
        public void Inject_RejectsNullCallback()
        {
            Assert.Throws<ArgumentNullException>(() => new ComponentsContainer().Inject(null));
        }

        [Test]
        public void Inject_RepeatedCallsUseTheSuppliedInjectorAgain()
        {
            var components = new ComponentsContainer();
            var component = components.Add<FirstComponent>();
            var firstContainer = new List<object>();
            var secondContainer = new List<object>();

            components.Inject(firstContainer.Add);
            components.Inject(secondContainer.Add);

            CollectionAssert.AreEqual(new object[] { component }, firstContainer);
            CollectionAssert.AreEqual(new object[] { component }, secondContainer);
        }

        [Test]
        public void Inject_CallbackMutationDoesNotChangeTheCurrentSnapshot()
        {
            var components = new ComponentsContainer();
            var first = components.Add<FirstComponent>();
            var second = components.Add<SecondComponent>();
            var visited = new List<object>();
            ThirdComponent added = null;

            components.Inject(component =>
            {
                visited.Add(component);
                if (ReferenceEquals(component, first))
                {
                    components.Remove<SecondComponent>();
                    added = components.Add<ThirdComponent>();
                }
            });

            CollectionAssert.AreEqual(new object[] { first, second }, visited);
            visited.Clear();
            components.Inject(visited.Add);
            CollectionAssert.AreEqual(new object[] { first, added }, visited);
        }

        [Test]
        public void Inject_PropagatesContainerFailure()
        {
            var components = new ComponentsContainer();
            components.Add<FirstComponent>();
            components.Add<SecondComponent>();
            var failure = new InvalidOperationException("Missing dependency");
            var calls = 0;

            var actual = Assert.Throws<InvalidOperationException>(() => components.Inject(_ =>
            {
                calls++;
                throw failure;
            }));

            Assert.AreSame(failure, actual);
            Assert.AreEqual(1, calls);
        }

        [Test]
        public void Inject_UsesUpdatedOrderAfterDeserialization()
        {
            var components = new ComponentsContainer();
            var first = components.Add<FirstComponent>();
            var second = components.Add<SecondComponent>();
            second.Order = -1;
            ((UnityEngine.ISerializationCallbackReceiver)components).OnAfterDeserialize();
            var visited = new List<object>();

            components.Inject(visited.Add);

            CollectionAssert.AreEqual(new object[] { second, first }, visited);
        }
    }
}
