using System;
using System.Collections.Generic;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        private const string MissingRequiredMenuPath = "Validation/Show rows with missing required components";
        private readonly HashSet<Type> _requiredComponents = new HashSet<Type>();
        private readonly Dictionary<Object, HashSet<Type>> _missingRequiredComponents = new Dictionary<Object, HashSet<Type>>();

        private void RefreshRequirements()
        {
            _requiredComponents.Clear();
            _missingRequiredComponents.Clear();
            if (AssetType == null || string.IsNullOrEmpty(_containerPath)) return;
            foreach (var profile in ComponentRequirementsNavigation.FindProfiles(AssetType, _containerPath))
            {
                if (ComponentRequirementsValidator.ValidateProfile(profile).Count > 0) continue;
                foreach (var requirement in profile.GetRequirements(out _))
                    _requiredComponents.Add(ComponentRequirementsProfile.ResolveType(requirement.TypeName));
            }
        }

        private bool HasMissingRequiredComponents(Object asset) =>
            asset != null && _missingRequiredComponents.TryGetValue(asset, out var missing) && missing.Count > 0;

        private bool IsMissingRequiredComponent(Object asset, Type type) =>
            asset != null && _missingRequiredComponents.TryGetValue(asset, out var missing) && missing.Contains(type);

        private void ToggleMissingRequiredFilter()
        {
            _search.value = ComponentTableFilter.ToggleMissingRequiredFilter(_query);
            FocusSearch();
        }
    }
}
