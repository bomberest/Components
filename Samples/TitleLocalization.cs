using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization;

namespace Anvelop.Components.Samples
{
    [Serializable]
    public sealed class TitleLocalization : ComponentBase, IComponentOrder, ISerializationCallbackReceiver
    {
        [SerializeField]
        private LocalizedString _localizedKey = new();

        // Retain old serialized string keys until this component is saved again.
        [SerializeField, HideInInspector]
        private string _key;

        public LocalizedString Key
        {
            get => _localizedKey;
            set => _localizedKey = value ?? new LocalizedString();
        }

        public override string Group => "Localization";
        int IComponentOrder.Order => -10;

        void ISerializationCallbackReceiver.OnBeforeSerialize() => MigrateKey();
        void ISerializationCallbackReceiver.OnAfterDeserialize() => MigrateKey();

        private void MigrateKey()
        {
            if (string.IsNullOrEmpty(_key))
                return;

            _localizedKey ??= new LocalizedString();
            if (_localizedKey.TableEntryReference.ReferenceType == UnityEngine.Localization.Tables.TableEntryReference.Type.Empty)
                _localizedKey.TableEntryReference = _key;
            _key = null;
        }
    }

    [Serializable]
    public sealed class DescriptionLocalization : ComponentBase, IComponentOrder, ISerializationCallbackReceiver
    {
        [SerializeField]
        private LocalizedString _localizedKey = new();

        // Retain old serialized string keys until this component is saved again.
        [SerializeField, HideInInspector]
        private string _key;

        public LocalizedString Key
        {
            get => _localizedKey;
            set => _localizedKey = value ?? new LocalizedString();
        }

        public override string Group => "Localization";
        int IComponentOrder.Order => 0;

        void ISerializationCallbackReceiver.OnBeforeSerialize() => MigrateKey();
        void ISerializationCallbackReceiver.OnAfterDeserialize() => MigrateKey();

        private void MigrateKey()
        {
            if (string.IsNullOrEmpty(_key))
                return;

            _localizedKey ??= new LocalizedString();
            if (_localizedKey.TableEntryReference.ReferenceType == UnityEngine.Localization.Tables.TableEntryReference.Type.Empty)
                _localizedKey.TableEntryReference = _key;
            _key = null;
        }
    }

    [Serializable]
    public sealed class View : ComponentBase, IComponentOrder
    {
        public override string Group => "View";
        int IComponentOrder.Order => 10;
    }

    [Serializable]
    public sealed class TagsComponent : ComponentBase, IComponentOrder
    {
        [SerializeField]
        private List<string> _tags;

        public override string Group => "Tags";
        int IComponentOrder.Order => 11;
        public List<string> Tags
        {
            get => _tags;
            set => _tags = value;
        }
    }
}