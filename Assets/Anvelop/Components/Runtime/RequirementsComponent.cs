using System;
using UnityEngine;

namespace Anvelop.Components
{
    public enum ComponentRequirementsMode
    {
        [InspectorName("Type")]
        ByType = 0,
        [InspectorName("Type + Profile")]
        ByTypeAndProfile = 1,
        [InspectorName("Profile")]
        ByProfile = 2,
        None = 3
    }

    [Serializable]
    public sealed class RequirementsComponent : ISystemComponent
    {
        [SerializeField]
        private ComponentRequirementsMode _mode = ComponentRequirementsMode.ByTypeAndProfile;
        // Profiles are Editor assets. A GUID keeps the link stable without including them in player builds.
        [SerializeField, HideInInspector]
        private string _profileGuid;
        public ComponentRequirementsMode Mode
        {
            get => _mode;
            set => _mode = value;
        }
        public string ProfileGuid
        {
            get => _profileGuid;
            set => _profileGuid = value;
        }
    }
}