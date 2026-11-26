using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        private static IEnumerable<ComponentsTableExtensions.Command> SelectionChartCommands()
        {
            for (var index = 0; index < ComponentTableChartWindow.Kinds.Length; index++)
            {
                var kind = index;
                yield return new ComponentsTableExtensions.Command("Selection/Charts/" + ComponentTableChartWindow.Kinds[index] + "…",
                    context => context.Window.OpenSelectionChart(context, kind),
                    context => context.SelectedCells.Count > 0,
                    40 + index, false, "cellCommands", cellCommand: true);
            }
        }

        private void OpenSelectionChart(ComponentsTableContext context, int kind) =>
            ComponentTableChartWindow.Open(this, BuildChartData(context), kind);

        internal ComponentTableChartData BuildChartData(ComponentsTableContext context)
        {
            var selection = context.SelectedCells.ToArray();
            var selectedOwners = selection.Select(cell => cell.Owner).ToHashSet();
            var owners = context.VisibleAssets.Where(selectedOwners.Contains).ToArray();
            var ownerIndices = owners.Select((owner, index) => (owner, index)).ToDictionary(item => item.owner, item => item.index);
            var data = new ComponentTableChartData { Labels = Enumerable.Range(1, owners.Length).Select(index => index.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray() };
            var numbers = new Dictionary<string, ComponentTableChartData.ValueSeries>();
            var labels = new Dictionary<string, ComponentTableChartData.LabelsColumn>();
            foreach (var cell in selection)
            {
                if (!ownerIndices.TryGetValue(cell.Owner, out var row)) continue;
                if (cell.TryGetNumber(out var value) && IsFiniteNumber(value))
                {
                    if (!numbers.TryGetValue(cell.Target.ColumnKey, out var series))
                    {
                        series = new ComponentTableChartData.ValueSeries { Name = ColumnTitle(cell.Target), Values = new double?[owners.Length] };
                        numbers.Add(cell.Target.ColumnKey, series);
                    }
                    series.Values[row] = value;
                }
                else if (cell.TryGetValue(out var text) && (text is string || typeof(Object).IsAssignableFrom(cell.ValueType)))
                {
                    var label = text is Object asset ? asset.name : text as string ?? "(None)";
                    if (string.IsNullOrEmpty(label)) label = "(Empty)";
                    if (!labels.TryGetValue(cell.Target.ColumnKey, out var column))
                    {
                        column = new ComponentTableChartData.LabelsColumn { Name = ColumnTitle(cell.Target), Values = new string[owners.Length], Keys = new object[owners.Length] };
                        labels.Add(cell.Target.ColumnKey, column);
                    }
                    column.Values[row] = label; column.Keys[row] = text ?? label;
                }
                else data.Skipped++;
            }
            data.Series = OrderedColumns().Where(column => numbers.ContainsKey(column.name)).Select(column => numbers[column.name]).ToList();
            data.LabelColumns = OrderedColumns().Where(column => labels.ContainsKey(column.name)).Select(column => labels[column.name]).ToList();
            return data;
        }
    }
}
