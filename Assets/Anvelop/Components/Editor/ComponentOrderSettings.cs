using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anvelop.Components.Editor
{
    [FilePath("ProjectSettings/AnvelopComponentOrder.asset", FilePathAttribute.Location.ProjectFolder)]
#if UNITY_6000_6_OR_NEWER
    // The revision and window subscriptions track Editor changes throughout the session.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal sealed class ComponentOrderSettings : ScriptableSingleton<ComponentOrderSettings>
    {
        [Serializable]
        private sealed class Override { public string Type; public int Order; }
        [SerializeField] private List<Override> _overrides = new List<Override>();
        private Dictionary<string, int> _lookup;
        private string _signature;
        internal static event Action Changed;
        internal static int Revision { get; private set; }
        internal string Fingerprint => "component-order-v2|" + Signature();
        internal bool HasOverrides => _overrides.Count > 0;

        private void OnEnable()
        {
            _signature = Signature();
            Undo.undoRedoPerformed -= UndoRedo;
            Undo.undoRedoPerformed += UndoRedo;
        }
        private void OnDisable() => Undo.undoRedoPerformed -= UndoRedo;
        private string Signature() => string.Join("|", _overrides.OrderBy(item => item.Type, StringComparer.Ordinal)
            .Select(item => item.Type + ":" + item.Order));
        private void UndoRedo()
        {
            if (_signature != Signature()) NotifyChanges();
        }
        internal void NotifyChanges()
        {
            _lookup = null; _signature = Signature(); Revision++;
            Save(true); Changed?.Invoke();
        }
        internal bool TryGetOrder(Type type, out int order)
        {
            if (_lookup == null) _lookup = _overrides.ToDictionary(item => item.Type, item => item.Order);
            order = 0;
            return type != null && _lookup.TryGetValue(type.AssemblyQualifiedName, out order);
        }
        internal int Order(IComponent component) => TryGetOrder(ComponentsContainer.ComponentType(component), out var order)
            ? order : ComponentsContainer.Resolve(component) is IComponentOrder source ? source.Order : 0;
        internal int Compare(IComponent left, IComponent right)
        {
            if (ReferenceEquals(left, right)) return 0;
            if (left == null) return 1;
            if (right == null) return -1;
            var system = ComponentsContainer.IsSystemComponent(right).CompareTo(ComponentsContainer.IsSystemComponent(left));
            if (system != 0) return system;
            var comparison = Order(left).CompareTo(Order(right));
            if (comparison != 0) return comparison;
            var leftType = ComponentsContainer.ComponentType(left) ?? left.GetType();
            var rightType = ComponentsContainer.ComponentType(right) ?? right.GetType();
            comparison = StringComparer.OrdinalIgnoreCase.Compare(leftType.Name, rightType.Name);
            return comparison != 0 ? comparison : StringComparer.Ordinal.Compare(leftType.AssemblyQualifiedName, rightType.AssemblyQualifiedName);
        }
        internal int CompareWithinGroups(IComponent left, IComponent right)
        {
            if (left == null || right == null) return Compare(left, right);
            if (ComponentsContainer.IsSystemComponent(left) != ComponentsContainer.IsSystemComponent(right)) return Compare(left, right);
            var a = ComponentsContainer.GetGroup(left); var b = ComponentsContainer.GetGroup(right);
            if (a.Length == 0 && b.Length > 0) return 1;
            if (b.Length == 0 && a.Length > 0) return -1;
            var comparison = StringComparer.OrdinalIgnoreCase.Compare(a, b);
            if (comparison != 0) return comparison;
            return Compare(left, right);
        }
        internal void SetOrder(Type type, int order)
        {
            if (TryGetOrder(type, out var current) && current == order) return;
            Undo.RecordObject(this, "Change component order"); Set(type, order); NotifyChanges();
        }
        private void Set(Type type, int order)
        {
            var entry = _overrides.FirstOrDefault(item => item.Type == type.AssemblyQualifiedName);
            if (entry == null) _overrides.Add(new Override { Type = type.AssemblyQualifiedName, Order = order });
            else entry.Order = order;
        }
        internal void Reset(Type type)
        {
            if (!TryGetOrder(type, out _)) return;
            Undo.RecordObject(this, "Reset component order");
            _overrides.RemoveAll(item => item.Type == type.AssemblyQualifiedName); NotifyChanges();
        }
        internal void ResetAll()
        {
            if (!HasOverrides) return;
            Undo.RecordObject(this, "Reset all component orders"); _overrides.Clear(); NotifyChanges();
        }
        internal void Reorder(IReadOnlyList<IComponent> components)
        {
            if (components.Count < 2) return;
            var start = Math.Min((long)components.Min(Order), int.MaxValue - (components.Count - 1L) * 10);
            Undo.RecordObject(this, "Reorder components");
            for (var index = 0; index < components.Count; index++)
            {
                var component = components[index]; var type = ComponentsContainer.ComponentType(component);
                var order = (int)(start + index * 10L);
                var scriptOrder = ComponentsContainer.Resolve(component) is IComponentOrder source ? source.Order : 0;
                if (order == scriptOrder) _overrides.RemoveAll(item => item.Type == type.AssemblyQualifiedName);
                else Set(type, order);
            }
            NotifyChanges();
        }
    }
}
