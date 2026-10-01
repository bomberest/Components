using System.Globalization;
using System.Linq;
using Anvelop.Components.Editor;
using UnityEditor;
using UnityEngine;

// This example intentionally lives outside the plugin and uses only its public API.
namespace TableExtensions
{
    public static class TableSelectionCommands
    {
        [InitializeOnLoadMethod]
        private static void Register()
        {
            ComponentsTableExtensions.Register("Custom/LogSum", LogSum,
                context => context.SelectedCells.Any(cell => cell.TryGetNumber(out _)));
            ComponentsTableExtensions.RegisterToolbarButton("TableExtensions.LogSum", "Log sum", LogSum,
                context => context.SelectedCells.Any(cell => cell.TryGetNumber(out _)),
                tooltip: "Log the sum of selected numeric cells to the Console");
        }

        private static void LogSum(ComponentsTableContext context)
        {
            double sum = 0;
            var count = 0;
            foreach (var cell in context.SelectedCells)
            {
                if (!cell.TryGetNumber(out var number)) continue;
                sum += number;
                count++;
            }
            Debug.Log($"Selection sum: {sum.ToString(CultureInfo.InvariantCulture)} ({count} numeric cells)");
        }
    }
}
