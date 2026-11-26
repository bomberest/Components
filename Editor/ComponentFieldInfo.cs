using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Anvelop.Components.Editor
{
#if UNITY_6000_6_OR_NEWER
    // Cached field metadata remains valid until the next code reload.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal sealed class ComponentFieldInfo
    {
        private static readonly Dictionary<(Type, string), ComponentFieldInfo> Cache = new Dictionary<(Type, string), ComponentFieldInfo>();
        internal static ComponentFieldInfo Get(Type type, string path)
        {
            var key = (type, path ?? "");
            if (!Cache.TryGetValue(key, out var value)) Cache[key] = value = new ComponentFieldInfo(type, key.Item2);
            return value;
        }
        internal FieldInfo LastField => fields.Count == 0 ? null : fields[fields.Count - 1];
        private readonly List<FieldInfo> fields = new List<FieldInfo>();
        internal readonly bool Supported;
        internal readonly bool ObjectReference;
        internal readonly bool ColorValue;
        internal readonly bool Alignable;
        internal readonly bool ImageValue;
        internal readonly bool MultilineValue;
        internal readonly Type ValueType;

        private ComponentFieldInfo(Type type, string path)
        {
            foreach (var segment in path.Split('.'))
            {
                FieldInfo field = null;
                for (var current = type; current != null && field == null; current = current.BaseType)
                    field = current.GetField(segment, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field == null) { fields.Clear(); return; }
                fields.Add(field); type = field.FieldType;
            }
            ObjectReference = typeof(UnityEngine.Object).IsAssignableFrom(type);
            ValueType = type;
            var lastField = fields[fields.Count - 1];
            MultilineValue = lastField.IsDefined(typeof(TextAreaAttribute), true) || lastField.IsDefined(typeof(MultilineAttribute), true);
            ImageValue = typeof(Sprite).IsAssignableFrom(type) || typeof(Texture).IsAssignableFrom(type);
            ColorValue = type == typeof(Color) || type == typeof(Color32);
            Alignable = type == typeof(string) || type == typeof(char)
                || type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
                || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)
                || type == typeof(float) || type == typeof(double);
            Supported = type.IsEnum || type == typeof(string) || type == typeof(bool) || type == typeof(char)
                || type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
                || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)
                || type == typeof(float) || type == typeof(double) || typeof(UnityEngine.Object).IsAssignableFrom(type)
                || ColorValue || type == typeof(Vector2) || type == typeof(Vector3) || type == typeof(Vector4)
                || type == typeof(Vector2Int) || type == typeof(Vector3Int) || type == typeof(Quaternion)
                || type == typeof(LayerMask) || type == typeof(Hash128);
        }

        internal bool Read(IComponent component, out object value)
        {
            value = component;
            if (fields.Count == 0 || component == null) return false;
            foreach (var field in fields)
            {
                if (value == null) return false;
                value = field.GetValue(value);
            }
            return true;
        }
    }

}
