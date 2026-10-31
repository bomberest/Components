using System;
using System.Collections.Generic;
using System.Collections;
using UnityEngine;

namespace Anvelop.Components
{
    [Serializable]
    public sealed partial class ComponentsContainer : IComponents, ISerializationCallbackReceiver
    {
        [SerializeReference]
        private List<IComponent> _components = new List<IComponent>();
        [NonSerialized]
        private ResolvedView _view;
        [NonSerialized]
        private bool _needsSort;

        public int Count => _components.Count;
        public IReadOnlyList<IComponent> Items
        {
            get
            {
                EnsureSorted();
                return _view ?? (_view = new ResolvedView(this));
            }
        }

        IReadOnlyList<IComponent> IComponents.Entries => Items;

        /// <summary>Finds the first assignable component in sorted order.</summary>
        public bool TryGet<T>(out T component) where T : class, IComponent
        {
            EnsureSorted();
            foreach (var item in _components)
            {
                if (Resolve(item) is T match)
                {
                    component = match;
                    return true;
                }
            }

            component = null;
            return false;
        }

        public bool Has<T>() where T : class, IComponent => TryGet<T>(out _);

        public T Add<T>() where T : class, IComponent, new() => Add(new T());

        /// <summary>Adds a unique concrete type; throws if that type already exists.</summary>
        public T Add<T>(T component) where T : class, IComponent
        {
            if (component == null)
                throw new ArgumentNullException(nameof(component));

            var type = component.GetType();
            if (!IsSupportedType(type))
                throw new ArgumentException(
                    "Components must be non-generic [Serializable] classes, not UnityEngine.Object types.",
                    nameof(component));

            foreach (var item in _components)
                if (ComponentType(item) == type)
                    throw new InvalidOperationException($"Component {type.FullName} already exists.");

            _components.Add(component);
            Sort();
            return component;
        }

        public bool Remove<T>() where T : class, IComponent
        {
            EnsureSorted();
            for (var i = 0; i < _components.Count; i++)
            {
                if (!(Resolve(_components[i]) is T) &&
                    !(ComponentType(_components[i]) is Type type && typeof(T).IsAssignableFrom(type)))
                    continue;
                _components.RemoveAt(i);
                return true;
            }

            return false;
        }

        /// <summary>Call after changing an instance's Group or Order at runtime.</summary>
        public void Sort()
        {
            _components.Sort(Compare);
            _needsSort = false;
        }

        public static bool IsSupportedType(Type type)
        {
            return type != null && type.IsClass && !type.IsAbstract && !type.IsGenericType
                   && !type.ContainsGenericParameters && typeof(IComponent).IsAssignableFrom(type)
                   && Attribute.IsDefined(type, typeof(SerializableAttribute), false)
                   && !typeof(UnityEngine.Object).IsAssignableFrom(type) && type != typeof(SharedComponentReference);
        }

        /// <summary>Returns the trimmed group name, or an empty string for ungrouped components.</summary>
        public static string GetGroup(IComponent component)
        {
            if (IsSystemComponent(component)) return "System";
            var group = (Resolve(component) as IComponentGroup)?.Group;
            return string.IsNullOrWhiteSpace(group) ? string.Empty : group.Trim();
        }

        public static int Compare(IComponent left, IComponent right)
        {
            if (ReferenceEquals(left, right)) return 0;
            if (left == null) return 1;
            if (right == null) return -1;
            var system = IsSystemComponent(right).CompareTo(IsSystemComponent(left));
            if (system != 0) return system;
            var leftGroup = GetGroup(left);
            var rightGroup = GetGroup(right);
            if (leftGroup.Length == 0 && rightGroup.Length != 0) return 1;
            if (leftGroup.Length != 0 && rightGroup.Length == 0) return -1;
            var result = StringComparer.OrdinalIgnoreCase.Compare(leftGroup, rightGroup);
            if (result != 0) return result;
            result = (Resolve(left) is IComponentOrder a ? a.Order : 0)
                .CompareTo(Resolve(right) is IComponentOrder b ? b.Order : 0);
            if (result != 0) return result;
            var leftType = ComponentType(left) ?? left.GetType();
            var rightType = ComponentType(right) ?? right.GetType();
            result = StringComparer.OrdinalIgnoreCase.Compare(leftType.Name, rightType.Name);
            return result != 0
                ? result
                : StringComparer.Ordinal.Compare(leftType.AssemblyQualifiedName, rightType.AssemblyQualifiedName);
        }

        public static IComponent Resolve(IComponent component) =>
            component is SharedComponentReference reference ? reference.Value : component;

        public static bool IsSystemComponent(IComponent component) =>
            typeof(ISystemComponent).IsAssignableFrom(ComponentType(component) ?? typeof(object));

        public static Type ComponentType(IComponent component) => component is SharedComponentReference reference
            ? reference.ComponentType
            : component?.GetType();

        /// <summary>Finds only directly owned values; shared references cannot form chains or cycles.</summary>
        public IComponent FindLocal(Type type)
        {
            if (type == null) return null;
            foreach (var item in _components)
                if (item != null && item.GetType() == type)
                    return item;
            return null;
        }

        public void AddReference(ComponentsAsset source, Type type)
        {
            var reference = new SharedComponentReference(source, type);
            foreach (var item in _components)
                if (ComponentType(item) == type)
                    throw new InvalidOperationException($"Component {type.FullName} already exists.");
            _components.Add(reference);
            Sort();
        }

        // Resolve on access so replacing a source component never leaves a stale cached instance.
        private sealed class ResolvedView : IReadOnlyList<IComponent>
        {
            private readonly ComponentsContainer owner;

            internal ResolvedView(ComponentsContainer owner)
            {
                this.owner = owner;
            }

            public int Count => owner._components.Count;
            public IComponent this[int index] => Resolve(owner._components[index]);

            public IEnumerator<IComponent> GetEnumerator()
            {
                foreach (var item in owner._components) yield return Resolve(item);
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private void EnsureSorted()
        {
            if (_needsSort) Sort();
        }

        void ISerializationCallbackReceiver.OnBeforeSerialize()
        {
        }

        void ISerializationCallbackReceiver.OnAfterDeserialize()
        {
            _components = _components ?? new List<IComponent>();
            _view = null;
            // Nested managed references may not have finished deserializing yet.
            _needsSort = true;
        }
    }
}