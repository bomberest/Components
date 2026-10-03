using System;
using System.Collections.Generic;
using System.Linq;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    // One serialized editing buffer per visible owner/component, shared by its
    // field columns and pinned copies. Leases bound its lifetime to recycled views.
    internal sealed class ComponentTableEditSessions : IDisposable
    {
        private sealed class Entry
        {
            internal ComponentMultiEditSession Session;
            internal int References;
        }
        internal sealed class Lease : IDisposable
        {
            internal ComponentMultiEditSession Session { get; }
            private Action release;
            internal Lease(ComponentMultiEditSession session, Action release) { Session = session; this.release = release; }
            public void Dispose() { var action = release; release = null; action?.Invoke(); }
        }

        private readonly Dictionary<(Object, Type, string), Entry> entries = new Dictionary<(Object, Type, string), Entry>();

        internal Lease Acquire(Object owner, string path, Type type)
        {
            var key = (owner, type, path);
            if (!entries.TryGetValue(key, out var entry))
            {
                entry = new Entry { Session = new ComponentMultiEditSession(new[] { owner }, path, type) };
                entries.Add(key, entry);
            }
            entry.References++;
            return new Lease(entry.Session, () =>
            {
                if (!entries.TryGetValue(key, out var current) || current != entry) return;
                if (--entry.References != 0) return;
                entries.Remove(key); entry.Session.Dispose();
            });
        }

        internal void Sync()
        {
            foreach (var entry in entries.Values.ToArray()) entry.Session.Sync();
        }

        public void Dispose()
        {
            foreach (var entry in entries.Values) entry.Session.Dispose();
            entries.Clear();
        }
    }
}
