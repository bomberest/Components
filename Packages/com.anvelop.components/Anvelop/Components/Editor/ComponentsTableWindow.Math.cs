using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        private static IEnumerable<ComponentsTableExtensions.Command> SelectionMathCommands()
        {
            yield return MathCommand("Sum", values => values.Sum(), 12);
            yield return MathCommand("Average", values => values.Average(), 13);
            yield return MathCommand("Minimum", values => values.Min(), 14);
            yield return MathCommand("Maximum", values => values.Max(), 15);
            yield return MathCommand("Median", SelectionMedian, 16);
            yield return MathCommand("Count", values => values.Count, 17);
        }

        private static ComponentsTableExtensions.Command MathCommand(string name, Func<List<double>, double> calculate, int priority) =>
            new ComponentsTableExtensions.Command("Selection/Math/" + name, context => LogSelectionMath(context, name, calculate),
                context => context.SelectedCells.Any(cell => cell.TryGetNumber(out var value) && IsFiniteNumber(value)),
                priority, false, "cellCommands", cellCommand: true);

        private static bool IsFiniteNumber(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private static double SelectionMedian(List<double> values)
        {
            values.Sort();
            var middle = values.Count / 2;
            return values.Count % 2 == 1 ? values[middle] : values[middle - 1] / 2 + values[middle] / 2;
        }

        private static void LogSelectionMath(ComponentsTableContext context, string name, Func<List<double>, double> calculate)
        {
            var values = new List<double>();
            foreach (var cell in context.SelectedCells)
                if (cell.TryGetNumber(out var value) && IsFiniteNumber(value)) values.Add(value);
            if (values.Count == 0) return;

            var result = calculate(values);
            var skipped = context.SelectedCells.Count - values.Count;
            var summary = values.Count + " numeric " + (values.Count == 1 ? "cell" : "cells")
                + (skipped == 0 ? "" : "; " + skipped + " skipped");
            context.ShowConsole();
            context.Log("Math / " + name + ": " + (IsFiniteNumber(result)
                    ? result.ToString(CultureInfo.InvariantCulture) : "result is outside the supported numeric range")
                + " (" + summary + ")", IsFiniteNumber(result) ? LogType.Log : LogType.Warning);
        }
    }
}
