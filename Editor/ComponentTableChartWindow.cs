using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    internal enum ComponentTableChartSort { SelectionOrder, Ascending, Descending }

    internal sealed class ComponentTableChartData
    {
        internal sealed class ValueSeries { internal string Name; internal double?[] Values; }
        internal sealed class LabelsColumn { internal string Name; internal string[] Values; internal object[] Keys; }
        internal string[] Labels = Array.Empty<string>();
        internal List<ValueSeries> Series = new List<ValueSeries>();
        internal List<LabelsColumn> LabelColumns = new List<LabelsColumn>();
        internal bool Counts;
        internal int Skipped;

        private static double? Finite(double? value) => value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value) ? value : null;

        internal ComponentTableChartData Prepare(int seriesIndex, int labelIndex, bool groupEqualValues, ComponentTableChartSort sort)
        {
            var result = new ComponentTableChartData { Skipped = Skipped };
            var selected = seriesIndex >= 0 && seriesIndex < Series.Count ? new[] { Series[seriesIndex] } : Series.ToArray();
            if (selected.Length == 0)
            {
                if (LabelColumns.Count == 0) return result;
                var column = LabelColumns[Math.Max(0, Math.Min(LabelColumns.Count - 1, labelIndex - 1))];
                var rows = Enumerable.Range(0, column.Values.Length).Where(row => column.Values[row] != null);
                var groups = groupEqualValues
                    ? rows.GroupBy(row => column.Keys?[row] ?? column.Values[row]).Select(group => (label: column.Values[group.First()], count: group.Count()))
                    : rows.Select(row => (label: column.Values[row], count: 1));
                if (sort == ComponentTableChartSort.Ascending) groups = groups.OrderBy(group => group.label, StringComparer.OrdinalIgnoreCase);
                else if (sort == ComponentTableChartSort.Descending) groups = groups.OrderByDescending(group => group.label, StringComparer.OrdinalIgnoreCase);
                var entries = groups.ToArray();
                result.Labels = entries.Select(entry => entry.label).ToArray(); result.Counts = true;
                result.Series.Add(new ValueSeries { Name = "Count · " + column.Name, Values = entries.Select(entry => (double?)entry.count).ToArray() });
                return result;
            }
            if (groupEqualValues)
            {
                var frequencies = selected.Select(series => series.Values.Select(Finite).Where(value => value.HasValue)
                    .GroupBy(value => value.Value).ToDictionary(group => group.Key, group => group.Count())).ToArray();
                IEnumerable<double> values = selected.SelectMany(series => series.Values).Select(Finite).Where(value => value.HasValue).Select(value => value.Value).Distinct();
                if (sort == ComponentTableChartSort.Ascending) values = values.OrderBy(value => value);
                else if (sort == ComponentTableChartSort.Descending) values = values.OrderByDescending(value => value);
                var keys = values.ToArray();
                result.Labels = keys.Select(value => value.ToString("R", CultureInfo.InvariantCulture)).ToArray(); result.Counts = true;
                for (var field = 0; field < selected.Length; field++)
                    result.Series.Add(new ValueSeries { Name = "Count · " + selected[field].Name,
                        Values = keys.Select(value => (double?)(frequencies[field].TryGetValue(value, out var count) ? count : 0)).ToArray() });
                return result;
            }
            var length = selected.Max(series => series.Values.Length);
            IEnumerable<int> indices = Enumerable.Range(0, length);
            double? SortValue(int row) => row < selected[0].Values.Length ? Finite(selected[0].Values[row]) : null;
            if (sort != ComponentTableChartSort.SelectionOrder)
            {
                var finiteFirst = indices.OrderBy(row => !SortValue(row).HasValue);
                indices = sort == ComponentTableChartSort.Ascending ? finiteFirst.ThenBy(SortValue) : finiteFirst.ThenByDescending(SortValue);
            }
            var ordered = indices.ToArray();
            var labels = labelIndex > 0 && labelIndex <= LabelColumns.Count ? LabelColumns[labelIndex - 1].Values : null;
            result.Labels = ordered.Select(row => labels != null ? row < labels.Length ? labels[row] ?? "—" : "—"
                : (row + 1).ToString(CultureInfo.InvariantCulture)).ToArray();
            foreach (var field in selected)
                result.Series.Add(new ValueSeries { Name = field.Name, Values = ordered.Select(row => row < field.Values.Length ? Finite(field.Values[row]) : null).ToArray() });
            return result;
        }
    }

#if UNITY_6000_6_OR_NEWER
    // Chart types and palette are fixed Editor definitions.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal sealed class ComponentTableChartWindow : EditorWindow
    {
        internal static readonly string[] Kinds = { "Bar chart", "Line chart", "Pie chart" };
        internal static readonly Color[] Colors = { new Color(.25f, .57f, .9f), new Color(.9f, .58f, .23f), new Color(.34f, .7f, .49f),
            new Color(.73f, .47f, .84f), new Color(.9f, .39f, .4f), new Color(.24f, .7f, .75f), new Color(.75f, .68f, .35f) };
        internal ComponentTableChartData Data { get; private set; }
        internal ComponentTableChartData DisplayData { get; private set; }
        private ComponentsTableWindow source;
        private int kind, seriesIndex = -1, labelIndex;
        private bool groupEqualValues;
        private bool changingSeriesChoices;
        private ComponentTableChartSort sortOrder;
        private ChartCanvas canvas;
        private ListView legend;
        private Label summary;
        private HelpBox error;
        private PopupField<int> series, labelsField;
        private string[] Labels => DisplayData.Labels;
        private ComponentTableChartData.ValueSeries[] Series => DisplayData.Series.ToArray();

        internal static ComponentTableChartWindow Open(ComponentsTableWindow table, ComponentTableChartData data, int type)
        {
            var window = CreateInstance<ComponentTableChartWindow>();
            window.source = table; window.Data = data; window.kind = Mathf.Clamp(type, 0, Kinds.Length - 1);
            if (window.kind == 2 && data.Series.Count > 0) window.seriesIndex = 0;
            window.groupEqualValues = window.kind == 2 || data.Series.Count == 0;
            if (data.Series.Count == 0 && data.LabelColumns.Count > 0) window.labelIndex = 1;
            window.titleContent = new GUIContent("Selection charts"); window.minSize = new Vector2(560, 380);
            var center = table != null ? table.position.center : EditorGUIUtility.GetMainWindowPosition().center;
            window.ShowUtility(); window.position = new Rect(center.x - 420, center.y - 280, 840, 560); return window;
        }

        private void OnEnable() { ComponentsTableThemes.Changed += ThemeChanged; AssemblyReloadEvents.beforeAssemblyReload += Close; }
        private void OnDisable() { ComponentsTableThemes.Changed -= ThemeChanged; AssemblyReloadEvents.beforeAssemblyReload -= Close; }
        private void ThemeChanged() { ComponentsTableThemes.Apply(rootVisualElement); canvas?.MarkDirtyRepaint(); }
        public void CreateGUI()
        {
            var root = rootVisualElement; root.Clear(); ComponentsTableThemes.Apply(root);
            root.AddToClassList("acmp-table-window"); root.AddToClassList("acmp-chart-window");
            if (Data == null) return;
            var heading = new VisualElement(); heading.AddToClassList("acmp-chart-heading"); root.Add(heading);
            summary = ComponentsEditorUI.Text("", "acmp-muted"); summary.name = "chartSummary"; heading.Add(summary);
            var controls = new VisualElement(); controls.AddToClassList("acmp-chart-controls"); root.Add(controls);
            var firstRow = new VisualElement(); firstRow.AddToClassList("acmp-chart-control-row"); controls.Add(firstRow);
            var secondRow = new VisualElement(); secondRow.AddToClassList("acmp-chart-control-row"); controls.Add(secondRow);
            var options = new VisualElement(); options.AddToClassList("acmp-chart-options"); controls.Add(options);
            var types = new PopupField<string>("Chart", Kinds.ToList(), kind) { name = "chartType", tooltip = "Chart type" };
            types.RegisterValueChangedCallback(evt =>
            {
                kind = Array.IndexOf(Kinds, evt.newValue);
                if (kind == 2 && seriesIndex < 0 && Data.Series.Count > 0) seriesIndex = 0;
                changingSeriesChoices = true;
                try { series.choices = SeriesChoices(); series.SetValueWithoutNotify(seriesIndex); }
                finally { changingSeriesChoices = false; }
                UpdateChart();
            }); firstRow.Add(types);
            var indices = SeriesChoices();
            series = new PopupField<int>("Values", indices, indices.IndexOf(seriesIndex), SeriesTitle, SeriesTitle) { name = "chartSeries" };
            series.RegisterValueChangedCallback(evt => { if (changingSeriesChoices) return; seriesIndex = evt.newValue; UpdateChart(); }); firstRow.Add(series);
            labelsField = new PopupField<int>("Labels", Enumerable.Range(0, Data.LabelColumns.Count + 1).ToList(), labelIndex, LabelTitle, LabelTitle) { name = "chartLabels" };
            labelsField.tooltip = "Only selected text and asset-reference cells are available. Row numbers do not expose asset names.";
            labelsField.RegisterValueChangedCallback(evt => { labelIndex = evt.newValue; UpdateChart(); }); secondRow.Add(labelsField);
            var grouping = new Toggle { name = "chartGroupValues", text = "Group equal values", value = groupEqualValues,
                tooltip = "Count occurrences of each selected value. Disable to show each selected value separately." };
            grouping.RegisterValueChangedCallback(evt => { groupEqualValues = evt.newValue; UpdateChart(); }); options.Add(grouping);
            var sorting = new PopupField<ComponentTableChartSort>("Sort values", Enum.GetValues(typeof(ComponentTableChartSort)).Cast<ComponentTableChartSort>().ToList(),
                (int)sortOrder, SortTitle, SortTitle) { name = "chartSort", tooltip = "Numeric order of values; when showing all columns, uses the first numeric column. Equal values retain their selection order." };
            sorting.RegisterValueChangedCallback(evt => { sortOrder = evt.newValue; UpdateChart(); }); secondRow.Add(sorting);
            var refresh = ComponentsEditorUI.Button("Use current selection", () =>
            {
                if (source == null) return;
                var selectedName = seriesIndex >= 0 ? Data.Series[seriesIndex].Name : null;
                var labelName = labelIndex > 0 ? Data.LabelColumns[labelIndex - 1].Name : null;
                Data = source.BuildChartData(source.GetContext());
                seriesIndex = selectedName == null ? -1 : Data.Series.FindIndex(item => item.Name == selectedName);
                if (kind == 2 && seriesIndex < 0 && Data.Series.Count > 0) seriesIndex = 0;
                labelIndex = Data.LabelColumns.FindIndex(item => item.Name == labelName) + 1;
                if (Data.Series.Count == 0 && labelIndex == 0 && Data.LabelColumns.Count > 0) labelIndex = 1;
                CreateGUI();
            }); refresh.name = "chartRefresh"; refresh.SetEnabled(source != null); heading.Add(refresh);
            canvas = new ChartCanvas { name = "selectionChart" }; canvas.AddToClassList("acmp-chart-canvas"); root.Add(canvas);
            legend = new ListView { name = "chartLegend", fixedItemHeight = 24, selectionType = SelectionType.None,
                makeItem = () =>
                {
                    var row = new VisualElement(); row.AddToClassList("acmp-chart-legend-row");
                    var swatch = new VisualElement { name = "chartSwatch" }; swatch.AddToClassList("acmp-chart-swatch"); row.Add(swatch);
                    var label = new Label { name = "chartLegendLabel" }; row.Add(label); return row;
                }, bindItem = (row, index) =>
                {
                    row.Q("chartSwatch").style.backgroundColor = Colors[index % Colors.Length];
                    var text = kind == 2 ? Labels[index] + " · " + (Series[0].Values[index].HasValue ? Number(Series[0].Values[index].Value) : "—") : Series[index].Name;
                    if (kind == 2)
                    {
                        var values = Series[0].Values; var maximum = values.Max(value => value ?? 0);
                        var fraction = (values[index] ?? 0) / maximum / values.Sum(value => (value ?? 0) / maximum);
                        text += (DisplayData.Counts ? " cells" : "") + " · " + (100 * fraction).ToString("0.#", CultureInfo.InvariantCulture) + "%";
                    }
                    row.Q<Label>("chartLegendLabel").text = text; row.tooltip = text;
                } };
            legend.AddToClassList("acmp-chart-legend"); root.Add(legend);
            error = new HelpBox("", HelpBoxMessageType.Info) { name = "chartMessage" }; root.Add(error);
            UpdateChart();
        }

        private string SeriesTitle(int index) => index < 0 ? "All numeric columns" : Data.Series[index].Name;
        private List<int> SeriesChoices() => kind == 2 && Data.Series.Count > 0 ? Enumerable.Range(0, Data.Series.Count).ToList()
            : Enumerable.Range(-1, Data.Series.Count + 1).ToList();
        private string LabelTitle(int index) => index == 0 ? "Row number" : Data.LabelColumns[index - 1].Name;
        private static string SortTitle(ComponentTableChartSort sort) => sort == ComponentTableChartSort.Ascending ? "Ascending"
            : sort == ComponentTableChartSort.Descending ? "Descending" : "Selection order";
        internal static string Number(double value) => value.ToString("G5", CultureInfo.InvariantCulture);
        private void UpdateChart()
        {
            series.SetEnabled(Data.Series.Count > 0);
            labelsField.SetEnabled(!groupEqualValues || Data.Series.Count == 0);
            DisplayData = Data.Prepare(seriesIndex, labelIndex, groupEqualValues, sortOrder);
            var selected = Series;
            var message = selected.Length == 0 || !selected.Any(item => item.Values.Any(value => value.HasValue))
                ? "Select numeric cells, text or asset references, then choose Use current selection."
                : kind == 2 && selected.Length != 1 ? "Choose one numeric column for a pie chart."
                : kind == 2 && selected[0].Values.Any(value => value < 0) ? "Pie charts require non-negative values. Use a bar or line chart for negative values."
                : kind == 2 && !selected[0].Values.Any(value => value > 0) ? "Pie charts need at least one positive value." : "";
            error.text = message; error.style.display = message.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            var count = selected.Sum(item => item.Values.Count(value => value.HasValue));
            summary.text = $"{Labels.Length} {(groupEqualValues ? "distinct values" : "rows")} · {count} values"
                + (Data.Skipped > 0 ? $" · {Data.Skipped} unsupported cells skipped" : "") + " · selection snapshot";
            if (groupEqualValues && selected.Length > 0)
                summary.text = $"{selected.Sum(item => item.Values.Sum(value => value ?? 0))} cells · {Labels.Length} distinct values · value frequencies · selection snapshot";
            summary.tooltip = summary.text;
            canvas.SetData(Labels, selected, kind, message.Length == 0);
            legend.itemsSource = message.Length > 0 ? Array.Empty<int>() : Enumerable.Range(0, kind == 2 ? Labels.Length : selected.Length).ToArray();
            legend.style.display = legend.itemsSource.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            legend.style.height = Math.Min(4, legend.itemsSource.Count) * legend.fixedItemHeight;
            legend.Rebuild();
        }

        private sealed class ChartCanvas : VisualElement
        {
            private string[] labels = Array.Empty<string>();
            private ComponentTableChartData.ValueSeries[] series = Array.Empty<ComponentTableChartData.ValueSeries>();
            private int kind;
            private bool valid;
            private readonly List<Label> axes = new List<Label>();
            private readonly List<VisualElement> pieLayers = new List<VisualElement>();
            private double[] pieStarts = Array.Empty<double>(), pieAngles = Array.Empty<double>();
            private Rect plot;
            private double magnitude = 1, low, high = 1;
            internal void SetData(string[] names, ComponentTableChartData.ValueSeries[] values, int type, bool canDraw)
            {
                labels = names; series = values; kind = type; valid = canDraw;
                foreach (var layer in pieLayers) layer.RemoveFromHierarchy(); pieLayers.Clear();
                if (valid && kind == 2 && labels.Length > 0)
                {
                    var maximum = series[0].Values.Max(value => value ?? 0);
                    var total = series[0].Values.Sum(value => (value ?? 0) / maximum);
                    pieStarts = new double[labels.Length]; pieAngles = new double[labels.Length];
                    double start = -Math.PI / 2;
                    for (var row = 0; row < labels.Length; row++)
                    {
                        pieStarts[row] = start; pieAngles[row] = (series[0].Values[row] ?? 0) / maximum / total * Math.PI * 2; start += pieAngles[row];
                    }
                    for (var offset = 0; offset < labels.Length; offset += 512)
                    {
                        var first = offset; var last = Math.Min(labels.Length, offset + 512);
                        var layer = new VisualElement { pickingMode = PickingMode.Ignore };
                        layer.style.position = Position.Absolute; layer.style.left = 0; layer.style.top = 0;
                        layer.style.width = Length.Percent(100); layer.style.height = Length.Percent(100);
                        layer.generateVisualContent += context => DrawPie(context.painter2D, first, last);
                        pieLayers.Add(layer); Add(layer);
                    }
                }
                LayoutAxes(); MarkDirtyRepaint();
            }
            internal ChartCanvas()
            {
                generateVisualContent += Draw;
                RegisterCallback<GeometryChangedEvent>(_ => { LayoutAxes(); MarkDirtyRepaint(); });
                RegisterCallback<PointerMoveEvent>(evt =>
                {
                    if (!valid || labels.Length == 0) { tooltip = ""; return; }
                    var point = (Vector2)evt.localPosition;
                    var row = Mathf.Clamp((int)((point.x - plot.x) / Math.Max(1, plot.width) * labels.Length), 0, labels.Length - 1);
                    if (kind == 2)
                    {
                        var center = plot.center; var angle = Math.Atan2(point.y - center.y, point.x - center.x) + Math.PI / 2;
                        if (angle < 0) angle += Math.PI * 2;
                        var max = series[0].Values.Max(value => value ?? 0);
                        var total = series[0].Values.Sum(value => (value ?? 0) / max); double end = 0;
                        row = 0;
                        for (; row < labels.Length - 1; row++) { end += (series[0].Values[row] ?? 0) / max / total * Math.PI * 2; if (angle < end) break; }
                    }
                    tooltip = labels[row] + "\n" + string.Join("\n", series.Select(item => item.Name + ": " + (item.Values[row].HasValue ? Number(item.Values[row].Value) : "—")));
                });
            }

            private float Y(double value) => plot.yMax - (float)((value / magnitude - low) / (high - low)) * plot.height;
            private void LayoutAxes()
            {
                foreach (var label in axes) label.RemoveFromHierarchy(); axes.Clear();
                plot = new Rect(72, 18, Math.Max(1, contentRect.width - 90), Math.Max(1, contentRect.height - 64));
                foreach (var layer in pieLayers) layer.MarkDirtyRepaint();
                if (!valid || labels.Length == 0 || kind == 2) return;
                var values = series.SelectMany(item => item.Values).Where(value => value.HasValue).Select(value => value.Value).ToArray();
                magnitude = Math.Max(1, values.Max(value => Math.Abs(value)));
                low = Math.Min(0, values.Min() / magnitude); high = Math.Max(0, values.Max() / magnitude); if (low == high) high = low + 1;
                for (var tick = 0; tick <= 4; tick++)
                    AddAxis(Number((low + (high - low) * tick / 4) * magnitude), 0, plot.yMax - plot.height * tick / 4 - 8, 64, TextAnchor.MiddleRight);
                var step = Math.Max(1, (int)Math.Ceiling(labels.Length / Math.Max(1, Math.Floor(plot.width / 100))));
                for (var row = 0; row < labels.Length; row += step)
                    AddAxis(labels[row], plot.x + (row + .5f) / labels.Length * plot.width - 46, plot.yMax + 8, 92, TextAnchor.MiddleCenter);
            }
            private void AddAxis(string text, float x, float y, float width, TextAnchor align)
            {
                var label = new Label(text) { tooltip = text, pickingMode = PickingMode.Ignore };
                label.AddToClassList("acmp-chart-axis"); label.style.left = x; label.style.top = y; label.style.width = width;
                label.style.unityTextAlign = align; axes.Add(label); Add(label);
            }
            private void Draw(MeshGenerationContext context)
            {
                if (!valid || labels.Length == 0) return;
                var painter = context.painter2D;
                if (kind == 2) return;
                painter.lineWidth = 1; painter.strokeColor = new Color(.5f, .5f, .5f, .3f);
                for (var tick = 0; tick <= 4; tick++)
                {
                    var y = plot.yMax - plot.height * tick / 4;
                    painter.BeginPath(); painter.MoveTo(new Vector2(plot.x, y)); painter.LineTo(new Vector2(plot.xMax, y)); painter.Stroke();
                }
                for (var field = 0; field < series.Length; field++)
                {
                    painter.fillColor = painter.strokeColor = Colors[field % Colors.Length]; painter.lineWidth = 2;
                    var connected = false;
                    for (var row = 0; row < labels.Length; row++)
                    {
                        var value = series[field].Values[row];
                        if (!value.HasValue) { if (connected) painter.Stroke(); connected = false; continue; }
                        var x = plot.x + (row + .5f) / labels.Length * plot.width; var y = Y(value.Value);
                        if (kind == 0)
                        {
                            var group = plot.width / labels.Length * .8f; var width = group / series.Length;
                            var left = x - group / 2 + width * field;
                            Rectangle(painter, new Rect(left, Math.Min(y, Y(0)), Math.Max(.5f, width - 1), Math.Max(1, Math.Abs(Y(0) - y))));
                        }
                        else
                        {
                            if (!connected) { painter.BeginPath(); painter.MoveTo(new Vector2(x, y)); connected = true; }
                            else painter.LineTo(new Vector2(x, y));
                        }
                    }
                    if (connected) painter.Stroke();
                    if (kind == 1 && labels.Length <= 100)
                        for (var row = 0; row < labels.Length; row++)
                            if (series[field].Values[row].HasValue) Rectangle(painter, new Rect(plot.x + (row + .5f) / labels.Length * plot.width - 2, Y(series[field].Values[row].Value) - 2, 4, 4));
                }
            }
            private void DrawPie(Painter2D painter, int first, int last)
            {
                var center = plot.center; var radius = Math.Min(plot.width, plot.height) / 2;
                for (var row = first; row < last; row++)
                {
                    var angle = pieAngles[row]; var start = pieStarts[row]; if (angle <= 0) continue;
                    painter.fillColor = Colors[row % Colors.Length]; painter.BeginPath(); painter.MoveTo(center);
                    var segments = Math.Max(2, (int)Math.Ceiling(angle * 24));
                    for (var step = 0; step <= segments; step++)
                    {
                        var a = start + angle * step / segments;
                        painter.LineTo(center + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * radius);
                    }
                    painter.ClosePath(); painter.Fill();
                }
            }
            private static void Rectangle(Painter2D painter, Rect rect)
            {
                painter.BeginPath(); painter.MoveTo(new Vector2(rect.xMin, rect.yMin)); painter.LineTo(new Vector2(rect.xMax, rect.yMin));
                painter.LineTo(new Vector2(rect.xMax, rect.yMax)); painter.LineTo(new Vector2(rect.xMin, rect.yMax)); painter.ClosePath(); painter.Fill();
            }
        }
    }
}
