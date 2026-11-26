using System;
using NUnit.Framework;

namespace Anvelop.Components.Tests
{
    public sealed class ComponentGroupSortingTests
    {
        [Serializable]
        public sealed class Named : ComponentBase, IComponentOrder
        {
            public override string Group => "Localization";
            public int Order => int.MaxValue;
        }

        [Serializable]
        public sealed class Plain : IComponent, IComponentOrder
        {
            public int Order => int.MinValue;
        }

        [Serializable]
        public sealed class Alpha : ComponentBase, IComponentOrder
        {
            public override string Group => " ";
            public int Order { get; set; }
        }

        [Serializable]
        public sealed class Beta : ComponentBase, IComponentOrder
        {
            public override string Group => null;
            public int Order { get; set; }
        }

        [Test]
        public void NamedGroupsPrecedeUngroupedRegardlessOfOrder()
        {
            var components = new ComponentsContainer();
            var plain = components.Add(new Plain());
            var named = components.Add(new Named());
            CollectionAssert.AreEqual(new IComponent[] { named, plain }, components.Items);
            Assert.That(ComponentsContainer.Compare(plain, named), Is.GreaterThan(0));
        }

        [Test]
        public void EmptyGroupsStillSortByOrderThenName()
        {
            var components = new ComponentsContainer();
            var beta = components.Add(new Beta { Order = -1 });
            var alpha = components.Add(new Alpha { Order = 0 });
            var named = components.Add(new Named());
            CollectionAssert.AreEqual(new IComponent[] { named, beta, alpha }, components.Items);
            beta.Order = 0;
            components.Sort();
            CollectionAssert.AreEqual(new IComponent[] { named, alpha, beta }, components.Items);
        }

        [Test]
        public void MissingReferencesFollowUngroupedComponents()
        {
            var plain = new Plain();
            Assert.That(ComponentsContainer.Compare(null, plain), Is.GreaterThan(0));
            Assert.That(ComponentsContainer.Compare(plain, null), Is.LessThan(0));
        }
    }
}
