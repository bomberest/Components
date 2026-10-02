using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Anvelop.Components.Editor
{
    [CreateAssetMenu(fileName = "ComponentRequirements", menuName = "Anvelop/Components/Requirements Profile")]
    public sealed class ComponentRequirementsProfile : ScriptableObject
    {
        public enum ProfileRole { Validation = 0, RequirementsOnly = 1 }
        [SerializeField] private ProfileRole _role = ProfileRole.Validation;
        [SerializeField] private MonoScript _assetScript;
        [SerializeField] private string _containerPath = "_components";
        [SerializeField] private List<string> _requiredTypes = new List<string>();
        [SerializeField] private ComponentRequirementsProfile _parent;

        public Type AssetType => _assetScript != null ? _assetScript.GetClass() : null;
        public string ContainerPath => ComponentContainerPaths.Resolve(AssetType, _containerPath);
        public IReadOnlyList<string> RequiredTypes => _requiredTypes;
        public ComponentRequirementsProfile Parent => _parent;
        public ProfileRole Role => _role;
        public bool IsValidationProfile => _role == ProfileRole.Validation;

        public readonly struct Requirement
        {
            public string TypeName { get; }
            public ComponentRequirementsProfile Source { get; }

            internal Requirement(string typeName, ComponentRequirementsProfile source)
            {
                TypeName = typeName;
                Source = source;
            }
        }

        public bool CanSetParent(ComponentRequirementsProfile candidate)
        {
            var visited = new HashSet<ComponentRequirementsProfile> { this };
            for (var current = candidate; current != null; current = current._parent)
                if (!visited.Add(current)) return false;
            return true;
        }

        /// <summary>Resolves only requirements, not the parent's target script or container.</summary>
        public IReadOnlyList<Requirement> GetRequirements(out string error)
        {
            error = null;
            var chain = new List<ComponentRequirementsProfile>();
            var visited = new HashSet<ComponentRequirementsProfile>();
            for (var current = this; current != null; current = current._parent)
            {
                if (!visited.Add(current))
                {
                    error = $"Requirements inheritance cycle detected at '{current.name}'. Remove the cyclic Parent reference.";
                    break;
                }
                chain.Add(current);
                using (var serialized = new SerializedObject(current))
                {
                    var parent = serialized.FindProperty("_parent");
                    if (parent.objectReferenceValue == null && parent.objectReferenceInstanceIDValue != 0)
                    {
                        error = $"Missing parent profile on '{current.name}'. Restore it or clear Parent.";
                        break;
                    }
                }
            }
            var result = new List<Requirement>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            // Ancestors own shared requirements; the child adds only its unique types.
            for (var i = chain.Count - 1; i >= 0; i--)
                foreach (var name in chain[i]._requiredTypes)
                    if (names.Add(name)) result.Add(new Requirement(name, chain[i]));
            return result;
        }

        public static Type ResolveType(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            try { return Type.GetType(name, false); }
            catch (ArgumentException) { return null; }
            catch (System.IO.FileLoadException) { return null; }
        }
    }
}
