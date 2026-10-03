using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    // Selection snapshots only: analysis never writes to assets or changes table ordering.
    internal sealed class ComponentTableAnalysis
    {
        internal sealed class Point { internal int Row; internal string Label, Group; internal double X; internal double? Y; }
        internal sealed class Bin { internal double Low, High; internal int[] Rows; }
        internal sealed class Path { internal Point[] Points; internal HashSet<double> RepeatedX; }
        internal int Kind, Count, Excluded;
        internal string XName, YName, Message = "", Summary = "";
        internal string[] Labels = Array.Empty<string>();
        internal Point[] Points = Array.Empty<Point>();
        internal Bin[] Bins = Array.Empty<Bin>();
        internal string[] Groups = Array.Empty<string>();
        internal Path[] Paths = Array.Empty<Path>();
        internal double Minimum, Maximum, Median;
        private static bool Finite(double? value) => value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value);
        private static double? At(double?[] values, int row) => row < values.Length && Finite(values[row]) ? values[row] : null;
        private static string N(double value) => ComponentTableChartWindow.Number(value);

        internal static ComponentTableAnalysis Build(ComponentTableChartData data, int kind, int x, int y, int bins, int group)
        {
            var result = new ComponentTableAnalysis { Kind = kind, Labels = data.Labels };
            if (data.Counts || y < 0 || y >= data.Series.Count)
            { result.Message = "Select numeric cells or columns, then choose Use current selection."; return result; }
            result.YName = data.Series[y].Name;
            if (kind == 4)
            {
                result.XName = result.YName; result.YName = "Asset count";
                var rows = Enumerable.Range(0, data.Labels.Length).Where(row => At(data.Series[y].Values, row).HasValue).ToArray();
                var values = rows.Select(row => data.Series[y].Values[row].Value).OrderBy(value => value).ToArray();
                result.Count = values.Length; result.Excluded = data.Labels.Length - values.Length;
                if (values.Length == 0) { result.Message = "No finite numeric values in this column."; return result; }
                result.Minimum = values[0]; result.Maximum = values[values.Length - 1];
                result.Median = values.Length % 2 == 1 ? values[values.Length / 2] : values[values.Length / 2 - 1] / 2 + values[values.Length / 2] / 2;
                var count = result.Minimum == result.Maximum ? 1 : bins > 0 ? Math.Max(1, Math.Min(100, bins)) : Math.Max(5, Math.Min(50, (int)Math.Ceiling(Math.Sqrt(values.Length))));
                var magnitude = Math.Max(Math.Abs(result.Minimum), Math.Abs(result.Maximum));
                if (magnitude == 0) magnitude = 1;
                var low = result.Minimum / magnitude; var high = result.Maximum / magnitude;
                var buckets = Enumerable.Range(0, count).Select(_ => new List<int>()).ToArray();
                foreach (var row in rows)
                {
                    var position = high == low ? 0 : (data.Series[y].Values[row].Value / magnitude - low) / (high - low);
                    var index = Math.Max(0, Math.Min(count - 1, (int)Math.Floor(position * count)));
                    buckets[index].Add(row);
                }
                result.Bins = buckets.Select((bucket, index) => new Bin
                {
                    Low = (low * (1d - (double)index / count) + high * index / count) * magnitude,
                    High = (low * (1d - (double)(index + 1) / count) + high * (index + 1) / count) * magnitude,
                    Rows = bucket.ToArray()
                }).ToArray();
                result.Summary = $"{result.Count} values · min {N(result.Minimum)} · median {N(result.Median)} · max {N(result.Maximum)}";
            }
            else
            {
                if (x < 0 || x >= data.Series.Count || x == y)
                { result.Message = "Choose two different numeric columns for X and Y."; return result; }
                result.XName = data.Series[x].Name;
                var points = new List<Point>();
                for (var row = 0; row < data.Labels.Length; row++)
                {
                    var vx = At(data.Series[x].Values, row); var vy = At(data.Series[y].Values, row);
                    if (vx.HasValue && (vy.HasValue || kind == 5)) points.Add(new Point { Row = row, Label = data.Labels[row], X = vx.Value, Y = vy,
                        Group = group >= 0 && group < data.LabelColumns.Count ? data.LabelColumns[group].Values[row] : result.YName });
                    if (vx.HasValue && vy.HasValue) result.Count++;
                }
                result.Excluded = data.Labels.Length - result.Count;
                result.Points = kind == 5 ? points.OrderBy(point => point.X).ThenBy(point => point.Row).ToArray() : points.ToArray();
                result.Groups = result.Points.Where(point => point.Y.HasValue).Select(point => point.Group).Distinct().ToArray();
                var grouped = result.Points.GroupBy(point => point.Group).ToDictionary(items => items.Key, items => items.ToArray());
                result.Paths = result.Groups.Select(name =>
                {
                    var members = grouped[name];
                    return new Path { Points = members, RepeatedX = members.Where(point => point.Y.HasValue).GroupBy(point => point.X)
                        .Where(items => items.Count() > 1).Select(items => items.Key).ToHashSet() };
                }).ToArray();
                if (result.Count == 0) result.Message = "No rows have both X and Y. Select both columns for the same assets.";
                result.Summary = $"{result.Count} assets · X: {result.XName} · Y: {result.YName}";
                if (kind == 5)
                {
                    result.Summary += " · sorted by X";
                    if (result.Paths.Any(path => path.RepeatedX.Count > 0))
                        result.Summary += " · repeated X values are not connected";
                }
            }
            if (result.Excluded > 0) result.Summary += $" · {result.Excluded} rows without values excluded";
            return result;
        }
    }

    internal sealed class ComponentTableAnalysisCanvas : VisualElement
    {
        private ComponentTableAnalysis data;
        private Rect plot;
        private readonly List<Label> axes = new List<Label>();
        private readonly List<(Vector2 position, ComponentTableAnalysis.Point point)> hits = new List<(Vector2, ComponentTableAnalysis.Point)>();
        private sealed class Primitive
        {
            internal ComponentTableAnalysis.Point Start, End;
            internal Color Color;
        }
        private readonly List<Primitive> primitives = new List<Primitive>();
        private readonly List<VisualElement> layers = new List<VisualElement>();
        private double xMagnitude, yMagnitude, xLow, xHigh, yLow, yHigh;
        internal void SetData(ComponentTableAnalysis value)
        {
            data = value; primitives.Clear();
            foreach (var layer in layers) layer.RemoveFromHierarchy(); layers.Clear();
            if (data.Message.Length == 0 && data.Kind != 4)
            {
                for (var group = 0; group < data.Paths.Length; group++)
                {
                    var path = data.Paths[group];
                    var color = ComponentTableChartWindow.Colors[group % ComponentTableChartWindow.Colors.Length];
                    ComponentTableAnalysis.Point previous = null;
                    foreach (var point in path.Points)
                    {
                        if (data.Kind == 5 && previous != null && previous.Y.HasValue && point.Y.HasValue && !path.RepeatedX.Contains(point.X) && !path.RepeatedX.Contains(previous.X))
                            primitives.Add(new Primitive { Start = previous, End = point, Color = color });
                        previous = point;
                        if (point.Y.HasValue) primitives.Add(new Primitive { Start = point, Color = color });
                    }
                }
                // Painter2D has a 65,535 vertex limit per VisualElement, including anti-aliasing.
                // Chunk drawing rather than dropping points from large selections.
                for (var offset = 0; offset < primitives.Count; offset += 512)
                {
                    var start = offset; var end = Math.Min(primitives.Count, start + 512);
                    var layer = new VisualElement { pickingMode = PickingMode.Ignore };
                    layer.style.position = Position.Absolute; layer.style.left = 0; layer.style.top = 0;
                    layer.style.width = Length.Percent(100); layer.style.height = Length.Percent(100);
                    layer.generateVisualContent += context => DrawPrimitives(context.painter2D, start, end);
                    layers.Add(layer); Add(layer);
                }
            }
            LayoutChart(); MarkDirtyRepaint();
        }
        internal ComponentTableAnalysisCanvas()
        {
            generateVisualContent += Draw;
            RegisterCallback<GeometryChangedEvent>(_ => { LayoutChart(); MarkDirtyRepaint(); });
            RegisterCallback<PointerLeaveEvent>(_ => tooltip = "");
            RegisterCallback<PointerMoveEvent>(evt =>
            {
                tooltip = "";
                if (data == null || data.Message.Length > 0 || !plot.Contains(evt.localPosition)) return;
                if (data.Kind == 4)
                {
                    var index = Mathf.Clamp((int)((evt.localPosition.x - plot.x) / plot.width * data.Bins.Length), 0, data.Bins.Length - 1);
                    var bin = data.Bins[index];
                    tooltip = ComponentTableChartWindow.Number(bin.Low) + " – " + ComponentTableChartWindow.Number(bin.High)
                        + (index == data.Bins.Length - 1 ? " (inclusive)" : " (upper bound excluded)")
                        + $"\n{bin.Rows.Length} assets ({100d * bin.Rows.Length / data.Count:0.#}%)"
                        + "\n" + string.Join("\n", bin.Rows.Take(8).Select(row => data.Labels[row]))
                        + (bin.Rows.Length > 8 ? $"\n… and {bin.Rows.Length - 8} more" : "");
                    return;
                }
                ComponentTableAnalysis.Point point = null;
                var distance = 100f;
                foreach (var hit in hits)
                {
                    var candidate = Vector2.SqrMagnitude(hit.position - (Vector2)evt.localPosition);
                    if (candidate > distance) continue;
                    distance = candidate; point = hit.point;
                }
                if (point == null) return;
                tooltip = point.Label + "\n" + data.XName + ": " + ComponentTableChartWindow.Number(point.X)
                    + "\n" + data.YName + ": " + ComponentTableChartWindow.Number(point.Y.Value);
            });
        }

        private static void Bounds(IEnumerable<double> values, bool zero, out double magnitude, out double low, out double high)
        {
            var all = values.ToArray();
            magnitude = all.Max(value => Math.Abs(value)); if (magnitude == 0) magnitude = 1;
            low = all.Min() / magnitude; high = all.Max() / magnitude;
            if (zero) { low = Math.Min(0, low); high = Math.Max(0, high); }
            if (low == high)
            {
                if (low == 0) { low = -.5; high = .5; }
                else if (low > 0) low -= .1;
                else high += .1;
            }
        }
        private float X(double value) => plot.x + (float)((value / xMagnitude - xLow) / (xHigh - xLow)) * plot.width;
        private float Y(double value) => plot.yMax - (float)((value / yMagnitude - yLow) / (yHigh - yLow)) * plot.height;
        private void LayoutChart()
        {
            foreach (var axis in axes) axis.RemoveFromHierarchy(); axes.Clear(); hits.Clear();
            plot = new Rect(76, 42, Math.Max(1, contentRect.width - 96), Math.Max(1, contentRect.height - 104));
            if (data == null || data.Message.Length > 0 || data.Count == 0) return;
            var histogram = data.Kind == 4;
            Bounds(histogram ? new[] { data.Minimum, data.Maximum } : data.Points.Where(point => point.Y.HasValue).Select(point => point.X), false, out xMagnitude, out xLow, out xHigh);
            Bounds(histogram ? data.Bins.Select(bin => (double)bin.Rows.Length) : data.Points.Where(point => point.Y.HasValue).Select(point => point.Y.Value), histogram, out yMagnitude, out yLow, out yHigh);
            if (histogram) { yMagnitude = Math.Max(4, Math.Ceiling(data.Bins.Max(bin => bin.Rows.Length) / 4d) * 4); yLow = 0; yHigh = 1; }
            // Histogram buckets have equal visual widths, including the single constant-value bucket.
            for (var tick = 0; tick <= 4; tick++)
            {
                var y = (yLow * (1 - tick / 4d) + yHigh * tick / 4d) * yMagnitude;
                Axis(ComponentTableChartWindow.Number(y), 0, plot.yMax - plot.height * tick / 4 - 9, 68, TextAnchor.MiddleRight);
                if (!histogram)
                {
                    var x = (xLow * (1 - tick / 4d) + xHigh * tick / 4d) * xMagnitude;
                    Axis(ComponentTableChartWindow.Number(x), plot.x + plot.width * tick / 4 - 40, plot.yMax + 4, 80, TextAnchor.MiddleCenter);
                }
            }
            if (histogram)
            {
                var step = Math.Max(1, (int)Math.Ceiling(data.Bins.Length / Math.Max(1, Math.Floor(plot.width / 95))));
                for (var index = 0; index < data.Bins.Length; index += step)
                    Axis(ComponentTableChartWindow.Number(data.Bins[index].Low), plot.x + plot.width * index / data.Bins.Length - 40, plot.yMax + 4, 80, TextAnchor.MiddleCenter);
                Axis(ComponentTableChartWindow.Number(data.Maximum), plot.xMax - 50, plot.yMax + 4, 80, TextAnchor.MiddleCenter);
            }
            Axis(data.YName, plot.x, 5, plot.width, TextAnchor.MiddleLeft);
            Axis(data.XName, plot.x, plot.yMax + 32, plot.width, TextAnchor.MiddleCenter);
            foreach (var point in data.Points.Where(point => point.Y.HasValue)) hits.Add((new Vector2(X(point.X), Y(point.Y.Value)), point));
            foreach (var layer in layers) layer.MarkDirtyRepaint();
        }
        private void Axis(string text, float x, float y, float width, TextAnchor anchor)
        {
            var label = new Label(text) { tooltip = text, pickingMode = PickingMode.Ignore };
            label.AddToClassList("acmp-chart-axis"); label.style.left = x; label.style.top = y; label.style.width = width;
            label.style.unityTextAlign = anchor; axes.Add(label); Add(label);
        }
        private void Draw(MeshGenerationContext context)
        {
            if (data == null || data.Message.Length > 0 || data.Count == 0) return;
            var painter = context.painter2D;
            painter.lineWidth = 1; painter.strokeColor = new Color(.5f, .5f, .5f, .25f);
            for (var tick = 0; tick <= 4; tick++)
            {
                var y = plot.yMax - plot.height * tick / 4;
                painter.BeginPath(); painter.MoveTo(new Vector2(plot.x, y)); painter.LineTo(new Vector2(plot.xMax, y)); painter.Stroke();
            }
            if (data.Kind == 4)
            {
                painter.fillColor = ComponentTableChartWindow.Colors[0];
                var width = plot.width / data.Bins.Length;
                for (var index = 0; index < data.Bins.Length; index++)
                {
                    var y = Y(data.Bins[index].Rows.Length);
                    if (data.Bins[index].Rows.Length > 0) Rectangle(painter, new Rect(plot.x + width * index + 1, y, Math.Max(.5f, width - 2), plot.yMax - y));
                }
                return;
            }
        }
        private void DrawPrimitives(Painter2D painter, int start, int end)
        {
            painter.lineWidth = 2;
            for (var index = start; index < end; index++)
            {
                var primitive = primitives[index];
                painter.fillColor = painter.strokeColor = primitive.Color;
                var point = primitive.Start;
                if (primitive.End != null)
                {
                    painter.BeginPath(); painter.MoveTo(new Vector2(X(point.X), Y(point.Y.Value)));
                    painter.LineTo(new Vector2(X(primitive.End.X), Y(primitive.End.Y.Value))); painter.Stroke();
                }
                else Rectangle(painter, new Rect(X(point.X) - 3, Y(point.Y.Value) - 3, 6, 6));
            }
        }
        private static void Rectangle(Painter2D painter, Rect rect)
        {
            painter.BeginPath(); painter.MoveTo(new Vector2(rect.xMin, rect.yMin)); painter.LineTo(new Vector2(rect.xMax, rect.yMin));
            painter.LineTo(new Vector2(rect.xMax, rect.yMax)); painter.LineTo(new Vector2(rect.xMin, rect.yMax)); painter.ClosePath(); painter.Fill();
        }
    }
}
