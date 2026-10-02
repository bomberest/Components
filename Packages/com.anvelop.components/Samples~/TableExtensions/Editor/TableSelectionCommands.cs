using System.Globalization;
using System.Linq;
using Anvelop.Components.Editor;
using UnityEditor;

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
                tooltip: "Log the sum of selected numeric cells to the table console");
            ComponentsTableExtensions.RegisterCellCommand("Math/Range", LogRange,
                context => context.SelectedCells.Any(cell => cell.TryGetNumber(out var value) && IsFinite(value)),
                refreshAfterExecute: false);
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
            context.Log($"Selection sum: {sum.ToString(CultureInfo.InvariantCulture)} ({count} numeric cells)");
        }

        private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private static void LogRange(ComponentsTableContext context)
        {
            var values = context.SelectedCells
                .Select(cell => cell.TryGetNumber(out var value) ? value : double.NaN)
                .Where(IsFinite).ToArray();
            if (values.Length == 0) return;
            var range = values.Max() - values.Min();
            context.ShowConsole();
            context.Log($"Math / Range: {range.ToString(CultureInfo.InvariantCulture)} ({values.Length} numeric cells)");
        }
    }
}
