using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Anvelop.Components
{
    [Serializable]
    public sealed partial class Components : IComponents, ISerializationCallbackReceiver
    {
        [SerializeReference] private List<IComponent> _components = new List<IComponent>();
        [NonSerialized] private ReadOnlyCollection<IComponent> _view;
        [NonSerialized] private bool _needsSort;

        public int Count => _components.Count;
        public IReadOnlyList<IComponent> Items
        {
            get
            {
                EnsureSorted();
                return _view ?? (_view = _components.AsReadOnly());
            }
        }

        IReadOnlyList<IComponent> IComponents.Components => Items;

        /// <summary>Finds the first assignable component in sorted order.</summary>
        public bool TryGet<T>(out T component) where T : class, IComponent
        {
            EnsureSorted();
            foreach (var item in _components)
            {
                if (item is T match)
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
                throw new ArgumentException("Components must be non-generic [Serializable] classes, not UnityEngine.Object types.", nameof(component));

            foreach (var item in _components)
                if (item != null && item.GetType() == type)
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
                if (!(_components[i] is T))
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
                && !typeof(UnityEngine.Object).IsAssignableFrom(type);
        }

        /// <summary>Returns the trimmed group name, or an empty string for ungrouped components.</summary>
        public static string GetGroup(IComponent component)
        {
            var group = (component as IComponentGroup)?.Group;
            return string.IsNullOrWhiteSpace(group) ? string.Empty : group.Trim();
        }

        public static int Compare(IComponent left, IComponent right)
        {
            if (ReferenceEquals(left, right)) return 0;
            if (left == null) return 1;
            if (right == null) return -1;
            var leftGroup = GetGroup(left);
            var rightGroup = GetGroup(right);
            if (leftGroup.Length == 0 && rightGroup.Length != 0) return 1;
            if (leftGroup.Length != 0 && rightGroup.Length == 0) return -1;
            var result = StringComparer.OrdinalIgnoreCase.Compare(leftGroup, rightGroup);
            if (result != 0) return result;
            result = (left is IComponentOrder a ? a.Order : 0)
                .CompareTo(right is IComponentOrder b ? b.Order : 0);
            if (result != 0) return result;
            var leftType = left.GetType();
            var rightType = right.GetType();
            result = StringComparer.OrdinalIgnoreCase.Compare(leftType.Name, rightType.Name);
            return result != 0 ? result
                : StringComparer.Ordinal.Compare(leftType.AssemblyQualifiedName, rightType.AssemblyQualifiedName);
        }

        private void EnsureSorted()
        {
            if (_needsSort) Sort();
        }

        void ISerializationCallbackReceiver.OnBeforeSerialize() { }

        void ISerializationCallbackReceiver.OnAfterDeserialize()
        {
            _components = _components ?? new List<IComponent>();
            _view = null;
            // Nested managed references may not have finished deserializing yet.
            _needsSort = true;
        }
    }
}
