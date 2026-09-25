using System;
using System.Collections.Generic;
using UnityEngine;

namespace Anvelop.Components.Samples
{
    [Serializable]
    public sealed class TitleLocalization : ComponentBase, IComponentOrder
    {
        [SerializeField]
        private string _key;
        public string Key
        {
            get => _key;
            set => _key = value;
        }
        public override string Group => "Localization";
        public int Order => -10;
    }

    [Serializable]
    public sealed class DescriptionLocalization : ComponentBase, IComponentOrder
    {
        [SerializeField]
        private string _key;
        public string Key
        {
            get => _key;
            set => _key = value;
        }
        public override string Group => "Localization";
        public int Order => -0;
    }

    [Serializable]
    public sealed class View : ComponentBase, IComponentOrder
    {
        public override string Group => "View";
        public int Order => 10;
    }

    [Serializable]
    public sealed class TagsComponent : ComponentBase, IComponentOrder
    {
        [SerializeField]
        private List<string> _tags;

        public override string Group => "Tags";
        public int Order => 11;
        public List<string> Tags
        {
            get => _tags;
            set => _tags = value;
        }
    }
}