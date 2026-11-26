using System.Collections.Generic;
using UnityEngine;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        private static IEnumerable<ComponentsTableExtensions.Command> SelectionOperationCommands()
        {
            yield return OperationCommand("Text/Replace…", ComponentTableOperation.Replace, 30);
            yield return OperationCommand("Text/Trim", ComponentTableOperation.Trim, 31);
            yield return OperationCommand("Text/Add prefix and suffix…", ComponentTableOperation.Affix, 32);
            yield return OperationCommand("Math/Multiply…", ComponentTableOperation.Multiply, 20);
            yield return OperationCommand("Math/Add or subtract…", ComponentTableOperation.Add, 21);
            yield return OperationCommand("Math/Clamp…", ComponentTableOperation.Clamp, 22);
            yield return OperationCommand("Math/Round…", ComponentTableOperation.Round, 23);
            yield return OperationCommand("Math/Normalize…", ComponentTableOperation.Normalize, 24);
            yield return OperationCommand("Math/Randomize…", ComponentTableOperation.Randomize, 25);
        }

        private static ComponentsTableExtensions.Command OperationCommand(string path, ComponentTableOperation operation, int priority) =>
            new ComponentsTableExtensions.Command("Selection/" + path, context =>
            {
                if (operation == ComponentTableOperation.Trim)
                {
                    var error = ComponentTableOperations.Apply(context, new ComponentTableOperations.Parameters { Operation = operation }, out var changed);
                    context.ShowConsole();
                    context.Log(error ?? $"Text / Trim: updated {changed} cells.", error == null ? LogType.Log : LogType.Warning);
                }
                else ComponentTableOperationWindow.Open(context, operation);
            }, context => ComponentTableOperations.CanApply(context, operation), priority, false, "cellCommands", cellCommand: true);
    }
}
