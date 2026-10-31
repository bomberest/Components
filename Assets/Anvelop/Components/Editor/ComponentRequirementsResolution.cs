using System;
using System.Collections.Generic;
using UnityEditor;

namespace Anvelop.Components.Editor
{
    internal sealed class ComponentRequirementsResolution
    {
        internal readonly HashSet<Type> Types = new HashSet<Type>();
        internal readonly List<string> Errors = new List<string>();
        internal ComponentRequirementsMode Mode;
        internal bool HasRequirements;
        private readonly Dictionary<string, ComponentRequirementsResolution> localProfiles = new Dictionary<string, ComponentRequirementsResolution>();

        internal static bool UsesType(ComponentRequirementsMode mode) =>
            mode == ComponentRequirementsMode.ByType || mode == ComponentRequirementsMode.ByTypeAndProfile;
        internal static bool UsesLocal(ComponentRequirementsMode mode) =>
            mode == ComponentRequirementsMode.ByTypeAndProfile || mode == ComponentRequirementsMode.ByProfile;

        // Compute profile inheritance once for a table refresh, then apply each row's local settings.
        internal static ComponentRequirementsResolution FromProfiles(IEnumerable<ComponentRequirementsProfile> profiles)
        {
            var result = new ComponentRequirementsResolution();
            foreach (var profile in profiles)
            {
                result.HasRequirements = true;
                var errors = ComponentRequirementsValidator.ValidateProfile(profile);
                foreach (var error in errors) result.Errors.Add(profile.name + ": " + error);
                if (errors.Count > 0) continue;
                foreach (var requirement in profile.GetRequirements(out _))
                    result.Types.Add(ComponentRequirementsProfile.ResolveType(requirement.TypeName));
            }
            return result;
        }

        internal static ComponentRequirementsResolution Resolve(SerializedProperty container, ComponentRequirementsResolution byType)
        {
            var result = new ComponentRequirementsResolution();
            var entry = ComponentEditorOperations.Find(container, typeof(RequirementsComponent));
            var settings = ComponentsContainer.Resolve(entry?.managedReferenceValue as IComponent) as RequirementsComponent;
            result.Mode = settings?.Mode ?? ComponentRequirementsMode.ByType;
            if (!Enum.IsDefined(typeof(ComponentRequirementsMode), result.Mode))
            {
                result.Errors.Add("Unknown requirements mode. Choose a valid mode in the Components inspector.");
                return result;
            }
            if (UsesType(result.Mode))
            {
                result.Types.UnionWith(byType.Types);
                result.Errors.AddRange(byType.Errors);
                result.HasRequirements = byType.HasRequirements;
            }
            if (UsesLocal(result.Mode))
            {
                result.HasRequirements = true;
                var guid = settings?.ProfileGuid ?? "";
                if (!byType.localProfiles.TryGetValue(guid, out var local))
                {
                    local = new ComponentRequirementsResolution();
                    var profile = LocalProfile(settings);
                    if (profile == null) local.Errors.Add(string.IsNullOrEmpty(guid)
                        ? "Select a requirements profile on the Requirements component."
                        : "The local requirements profile is missing. Select another profile on the Requirements component.");
                    else
                    {
                        var requirements = profile.GetRequirements(out var error);
                        if (error != null) local.Errors.Add(profile.name + ": " + error);
                        foreach (var requirement in requirements)
                        {
                            var type = ComponentRequirementsProfile.ResolveType(requirement.TypeName);
                            if (ComponentsContainer.IsSupportedType(type)) local.Types.Add(type);
                            else local.Errors.Add("Required component type is missing or unsupported in '" + requirement.Source.name + "': " + requirement.TypeName);
                        }
                    }
                    byType.localProfiles[guid] = local;
                }
                result.Types.UnionWith(local.Types);
                result.Errors.AddRange(local.Errors);
            }
            return result;
        }

        internal static ComponentRequirementsProfile LocalProfile(RequirementsComponent component) =>
            component != null && !string.IsNullOrEmpty(component.ProfileGuid)
                ? AssetDatabase.LoadAssetAtPath<ComponentRequirementsProfile>(AssetDatabase.GUIDToAssetPath(component.ProfileGuid)) : null;
    }
}
