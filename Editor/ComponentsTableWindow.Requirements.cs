using System;
using System.Collections.Generic;
using System.Linq;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        private const string MissingRequiredMenuPath = "Validation/Show rows with missing required components";
        private const string AddMissingVisibleMenuPath = "Validation/Add missing required components to visible rows";
        private const string AddMissingSelectedMenuPath = "Validation/Add missing required components to selected assets";
        private readonly HashSet<Type> _requiredComponents = new HashSet<Type>();
        private ComponentRequirementsResolution _typeRequirements = new ComponentRequirementsResolution();
        private IReadOnlyDictionary<Object, HashSet<Type>> _missingRequiredComponents => _data.MissingRequired;

        private void RefreshRequirements()
        {
            _requiredComponents.Clear();
            _typeRequirements = new ComponentRequirementsResolution();
            if (AssetType == null || string.IsNullOrEmpty(_containerPath)) return;
            _typeRequirements = ComponentRequirementsResolution.FromProfiles(ComponentRequirementsNavigation.FindProfiles(AssetType, _containerPath));
        }

        private bool HasMissingRequiredComponents(Object asset) =>
            asset != null && _missingRequiredComponents.TryGetValue(asset, out var missing) && missing.Count > 0;

        private bool IsMissingRequiredComponent(Object asset, Type type) =>
            asset != null && _missingRequiredComponents.TryGetValue(asset, out var missing) && missing.Contains(type);

        private void AddMissingRequiredFilter()
        {
            _search.value = ComponentTableFilter.AddMissingRequiredFilter(_query);
            FocusSearch();
        }

        private bool CanAddMissingRequiredComponents(IEnumerable<Object> owners) =>
            owners.Any(owner => HasMissingRequiredComponents(owner) && ComponentRequirementsValidator.CanEdit(owner));

        private void AddMissingRequiredComponents(IEnumerable<Object> owners)
        {
            // Keep the command's original scope even if is:missing removes repaired rows.
            var targets = owners.Where(owner => owner != null).Distinct().ToArray();
            Refresh(false);
            targets = targets.Where(owner => HasMissingRequiredComponents(owner) && ComponentRequirementsValidator.CanEdit(owner)).ToArray();
            if (targets.Length == 0) return;
            var added = 0;
            var changed = 0;
            ComponentEditorOperations.Edit(targets, _containerPath, "Add missing required components", container =>
            {
                var before = added;
                var owner = container.serializedObject.targetObject;
                var types = _missingRequiredComponents[owner].OrderBy(type => type.FullName, StringComparer.Ordinal).ToArray();
                foreach (var type in types)
                {
                    var entry = ComponentEditorOperations.Find(container, type);
                    if (ComponentsContainer.Resolve(entry?.managedReferenceValue as IComponent) != null) continue;
                    ComponentEditorOperations.Add(container, type);
                    added++;
                }
                if (added != before) changed++;
            });
            ClipboardMessage($"Added {added} required components to {changed} assets. Undo is available.");
        }
    }
}
