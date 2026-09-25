using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Anvelop.Components.Editor
{
    [CreateAssetMenu(fileName = "ComponentRequirements", menuName = "Anvelop/Components/Requirements Profile")]
    public sealed class ComponentRequirementsProfile : ScriptableObject
    {
        [SerializeField] private MonoScript _assetScript;
        [SerializeField] private string _containerPath = "_components";
        [SerializeField] private List<string> _requiredTypes = new List<string>();

        public Type AssetType => _assetScript != null ? _assetScript.GetClass() : null;
        public string ContainerPath => ComponentContainerPaths.Resolve(AssetType, _containerPath);
        public IReadOnlyList<string> RequiredTypes => _requiredTypes;

        public static Type ResolveType(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            try { return Type.GetType(name, false); }
            catch (ArgumentException) { return null; }
            catch (System.IO.FileLoadException) { return null; }
        }
    }
}
