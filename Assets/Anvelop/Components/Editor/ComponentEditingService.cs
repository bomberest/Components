using System;
using UnityEditor;

namespace Anvelop.Components.Editor
{
    // All batch edits use a private rollback boundary, including edits that should
    // join an existing Undo step on success. A failure never undoes an earlier edit.
    internal static class ComponentEditingService
    {
        internal static void Execute(string name, Action edit, bool newUndoGroup = true)
        {
            Undo.FlushUndoRecordObjects();
            var previousGroup = Undo.GetCurrentGroup();
            Undo.IncrementCurrentGroup();
            var checkpoint = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(name);
            try
            {
                edit();
                Undo.FlushUndoRecordObjects();
                Undo.CollapseUndoOperations(newUndoGroup ? checkpoint : previousGroup);
            }
            catch
            {
                Undo.FlushUndoRecordObjects();
                Undo.RevertAllDownToGroup(checkpoint);
                throw;
            }
        }
    }
}
