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
    internal sealed class ComponentTableChartData
    {
        internal sealed class ValueSeries { internal string Name; internal double?[] Values; }
        internal sealed class LabelsColumn { internal string Name; internal string[] Values; }
        internal string[] Labels = Array.Empty<string>();
        internal List<ValueSeries> Series = new List<ValueSeries>();
        internal List<LabelsColumn> LabelColumns = new List<LabelsColumn>();
        internal bool Counts;
        internal int Skipped;

        internal static ComponentTableChartData ValueFrequencies(ValueSeries series)
        {
            var groups = series.Values.Where(value => value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value))
                .GroupBy(value => value.Value).OrderBy(group => group.Key).ToArray();
            var data = new ComponentTableChartData { Counts = true, Labels = groups.Select(group => group.Key.ToString("R", CultureInfo.InvariantCulture)).ToArray() };
            data.Series.Add(new ValueSeries { Name = "Count · " + series.Name, Values = groups.Select(group => (double?)group.Count()).ToArray() });
            return data;
        }
    }

#if UNITY_6000_6_OR_NEWER
    // Chart types and palette are fixed Editor definitions.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal sealed class ComponentTableChartWindow : EditorWindow
    {
        internal static readonly string[] Kinds = { "Bar chart", "Line chart", "Pie chart", "Parameter relationship", "Value distribution", "Progression curve" };
        internal static readonly Color[] Colors = { new Color(.25f, .57f, .9f), new Color(.9f, .58f, .23f), new Color(.34f, .7f, .49f),
            new Color(.73f, .47f, .84f), new Color(.9f, .39f, .4f), new Color(.24f, .7f, .75f), new Color(.75f, .68f, .35f) };
        internal ComponentTableChartData Data { get; private set; }
        private ComponentsTableWindow source;
        private int kind, seriesIndex = -1, labelIndex, xIndex, binCount, groupIndex = -1;
        private ChartCanvas canvas;
        private ComponentTableAnalysisCanvas analysisCanvas;
        internal ComponentTableAnalysis Analysis { get; private set; }
        private ListView legend;
        private Label summary;
        private HelpBox error;
        private PopupField<int> series;
        private PopupField<int> xField, binsField, groupField, labelsField;
        private PopupField<string> pieModeField;
        private bool pieFrequencies = true;
        private ComponentTableChartData frequencyData;
        internal ComponentTableChartData PieData => frequencyData ?? Data;
        private string[] Labels => frequencyData != null ? frequencyData.Labels : labelIndex == 0 ? Data.Labels : Data.LabelColumns[labelIndex - 1].Values;
        private ComponentTableChartData.ValueSeries[] Series => frequencyData != null ? frequencyData.Series.ToArray() : seriesIndex < 0 ? Data.Series.ToArray() : new[] { Data.Series[seriesIndex] };

        internal static ComponentTableChartWindow Open(ComponentsTableWindow table, ComponentTableChartData data, int type)
        {
            var window = CreateInstance<ComponentTableChartWindow>();
            window.source = table; window.Data = data; window.kind = type;
            if (type >= 2 && data.Series.Count > 0) window.seriesIndex = type != 4 && type >= 3 && data.Series.Count > 1 ? 1 : 0;
            window.titleContent = new GUIContent("Selection charts"); window.minSize = new Vector2(560, 380);
            var center = table != null ? table.position.center : EditorGUIUtility.GetMainWindowPosition().center;
            window.ShowUtility(); window.position = new Rect(center.x - 420, center.y - 280, 840, 560); return window;
        }

        private void OnEnable() { ComponentsTableThemes.Changed += ThemeChanged; AssemblyReloadEvents.beforeAssemblyReload += Close; }
        private void OnDisable() { ComponentsTableThemes.Changed -= ThemeChanged; AssemblyReloadEvents.beforeAssemblyReload -= Close; }
        private void ThemeChanged() { ComponentsTableThemes.Apply(rootVisualElement); canvas?.MarkDirtyRepaint(); analysisCanvas?.MarkDirtyRepaint(); }
        public void CreateGUI()
        {
            var root = rootVisualElement; root.Clear(); ComponentsTableThemes.Apply(root);
            root.AddToClassList("acmp-table-window"); root.AddToClassList("acmp-chart-window");
            if (Data == null) return;
            var heading = new VisualElement(); heading.AddToClassList("acmp-chart-heading"); root.Add(heading);
            heading.Add(ComponentsEditorUI.Text("Selection charts", "acmp-section-title"));
            summary = ComponentsEditorUI.Text("", "acmp-muted"); summary.name = "chartSummary"; heading.Add(summary);
            var controls = new VisualElement(); controls.AddToClassList("acmp-chart-controls"); root.Add(controls);
            var types = new PopupField<string>(Kinds.ToList(), kind) { name = "chartType", tooltip = "Chart type" };
            types.RegisterValueChangedCallback(evt =>
            {
                kind = Array.IndexOf(Kinds, evt.newValue);
                if (kind >= 2 && seriesIndex < 0 && Data.Series.Count > 0) { seriesIndex = kind != 4 && kind >= 3 && Data.Series.Count > 1 ? 1 : 0; series.SetValueWithoutNotify(seriesIndex); }
                UpdateChart();
            }); controls.Add(types);
            var indices = Enumerable.Range(-1, Data.Series.Count + 1).ToList();
            series = new PopupField<int>("Values", indices, indices.IndexOf(seriesIndex), SeriesTitle, SeriesTitle) { name = "chartSeries" };
            series.RegisterValueChangedCallback(evt => { seriesIndex = evt.newValue; UpdateChart(); }); controls.Add(series);
            var numeric = Data.Series.Count > 0 ? Enumerable.Range(0, Data.Series.Count).ToList() : new List<int> { -1 };
            xField = new PopupField<int>("X", numeric, Data.Series.Count > 0 ? xIndex : 0, SeriesTitle, SeriesTitle) { name = "chartX" };
            xField.RegisterValueChangedCallback(evt => { xIndex = evt.newValue; UpdateChart(); }); controls.Insert(1, xField);
            binsField = new PopupField<int>("Bins", new List<int> { 0, 5, 10, 20, 30, 50 }, new List<int> { 0, 5, 10, 20, 30, 50 }.IndexOf(binCount), value => value == 0 ? "Auto" : value.ToString(), value => value == 0 ? "Auto" : value.ToString()) { name = "chartBins" };
            binsField.RegisterValueChangedCallback(evt => { binCount = evt.newValue; UpdateChart(); }); controls.Add(binsField);
            groupField = new PopupField<int>("Group", Enumerable.Range(-1, Data.LabelColumns.Count + 1).ToList(), groupIndex + 1,
                value => value < 0 ? "None" : Data.LabelColumns[value].Name, value => value < 0 ? "None" : Data.LabelColumns[value].Name) { name = "chartGroup" };
            groupField.RegisterValueChangedCallback(evt => { groupIndex = evt.newValue; UpdateChart(); }); controls.Add(groupField);
            labelsField = new PopupField<int>("Labels", Enumerable.Range(0, Data.LabelColumns.Count + 1).ToList(), labelIndex, LabelTitle, LabelTitle)
                { name = "chartLabels" };
            labelsField.RegisterValueChangedCallback(evt => { labelIndex = evt.newValue; UpdateChart(); }); controls.Add(labelsField);
            pieModeField = new PopupField<string>("Data", new List<string> { "Value frequencies", "Values per asset" }, pieFrequencies ? 0 : 1)
                { name = "chartPieMode", tooltip = "Value frequencies: each slice shows how many cells contain a number. Values per asset: slice size is the asset's numeric value." };
            pieModeField.RegisterValueChangedCallback(evt => { pieFrequencies = evt.newValue == "Value frequencies"; UpdateChart(); }); controls.Add(pieModeField);
            var refresh = ComponentsEditorUI.Button("Use current selection", () =>
            {
                if (source == null) return;
                var selectedName = seriesIndex >= 0 ? Data.Series[seriesIndex].Name : null;
                var xName = xIndex >= 0 && xIndex < Data.Series.Count ? Data.Series[xIndex].Name : null;
                var groupName = groupIndex >= 0 ? Data.LabelColumns[groupIndex].Name : null;
                Data = source.BuildChartData(source.GetContext());
                seriesIndex = selectedName == null ? -1 : Data.Series.FindIndex(item => item.Name == selectedName);
                if (kind >= 2 && seriesIndex < 0 && Data.Series.Count > 0) seriesIndex = 0;
                xIndex = Math.Max(0, Data.Series.FindIndex(item => item.Name == xName));
                groupIndex = Data.LabelColumns.FindIndex(item => item.Name == groupName);
                labelIndex = 0; CreateGUI();
            }); refresh.name = "chartRefresh"; refresh.SetEnabled(source != null); controls.Add(refresh);
            canvas = new ChartCanvas { name = "selectionChart" }; canvas.AddToClassList("acmp-chart-canvas"); root.Add(canvas);
            analysisCanvas = new ComponentTableAnalysisCanvas { name = "analysisChart" }; analysisCanvas.AddToClassList("acmp-chart-canvas"); root.Add(analysisCanvas);
            legend = new ListView { name = "chartLegend", fixedItemHeight = 24, selectionType = SelectionType.None,
                makeItem = () =>
                {
                    var row = new VisualElement(); row.AddToClassList("acmp-chart-legend-row");
                    var swatch = new VisualElement { name = "chartSwatch" }; swatch.AddToClassList("acmp-chart-swatch"); row.Add(swatch);
                    var label = new Label { name = "chartLegendLabel" }; row.Add(label); return row;
                }, bindItem = (row, index) =>
                {
                    row.Q("chartSwatch").style.backgroundColor = Colors[index % Colors.Length];
                    var text = kind >= 3 ? Analysis.Groups[index] : kind == 2 ? Labels[index] + " · " + (Series[0].Values[index].HasValue ? Number(Series[0].Values[index].Value) : "—") : Series[index].Name;
                    if (kind == 2 && (frequencyData != null || Data.Counts))
                        text += " cells · " + (100 * (Series[0].Values[index] ?? 0) / Series[0].Values.Sum(value => value ?? 0)).ToString("0.#", CultureInfo.InvariantCulture) + "%";
                    row.Q<Label>("chartLegendLabel").text = text; row.tooltip = text;
                } };
            legend.AddToClassList("acmp-chart-legend"); root.Add(legend);
            error = new HelpBox("", HelpBoxMessageType.Info) { name = "chartMessage" }; root.Add(error);
            UpdateChart();
        }

        private string SeriesTitle(int index) => index < 0 ? "All numeric columns" : Data.Series[index].Name;
        private string LabelTitle(int index) => index == 0 ? Data.Counts ? "Values" : "Asset names" : Data.LabelColumns[index - 1].Name;
        internal static string Number(double value) => value.ToString("G5", CultureInfo.InvariantCulture);
        private void UpdateChart()
        {
            var analytical = kind >= 3;
            canvas.name = analytical ? "basicChart" : "selectionChart";
            analysisCanvas.name = analytical ? "selectionChart" : "analysisChart";
            canvas.style.display = analytical ? DisplayStyle.None : DisplayStyle.Flex;
            analysisCanvas.style.display = analytical ? DisplayStyle.Flex : DisplayStyle.None;
            xField.style.display = analytical && kind != 4 ? DisplayStyle.Flex : DisplayStyle.None;
            xField.SetEnabled(Data.Series.Count > 0);
            binsField.style.display = kind == 4 ? DisplayStyle.Flex : DisplayStyle.None;
            groupField.style.display = analytical && kind != 4 && Data.LabelColumns.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            pieModeField.style.display = kind == 2 && !Data.Counts ? DisplayStyle.Flex : DisplayStyle.None;
            labelsField.style.display = analytical || kind == 2 && (pieFrequencies || Data.Counts) ? DisplayStyle.None : DisplayStyle.Flex;
            series.label = analytical ? kind == 4 ? "Value" : "Y" : "Values";
            series.SetEnabled(Data.Series.Count > 0);
            series.choices = kind >= 2 && Data.Series.Count > 0 ? Enumerable.Range(0, Data.Series.Count).ToList()
                : Enumerable.Range(-1, Data.Series.Count + 1).ToList();
            frequencyData = kind == 2 && pieFrequencies && !Data.Counts && seriesIndex >= 0
                ? ComponentTableChartData.ValueFrequencies(Data.Series[seriesIndex]) : null;
            if (analytical)
            {
                Analysis = ComponentTableAnalysis.Build(Data, kind, xIndex, seriesIndex, binCount, groupIndex);
                error.text = Analysis.Message; error.style.display = Analysis.Message.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                summary.text = Analysis.Summary + (Data.Skipped > 0 ? $" · {Data.Skipped} unsupported cells skipped" : "") + " · selection snapshot";
                analysisCanvas.SetData(Analysis);
                legend.style.display = kind == 4 || Analysis.Message.Length > 0 ? DisplayStyle.None : DisplayStyle.Flex;
                legend.style.height = Math.Min(4, Analysis.Groups.Length) * 24;
                legend.itemsSource = Enumerable.Range(0, Analysis.Groups.Length).ToArray(); legend.Rebuild();
                return;
            }
            Analysis = null; legend.style.display = DisplayStyle.Flex; legend.style.height = 96;
            var selected = Series;
            var message = selected.Length == 0 ? "Select numeric cells, text or asset references, then choose Use current selection."
                : kind == 2 && selected.Length != 1 ? "Choose one numeric column for a pie chart."
                : kind == 2 && selected[0].Values.Any(value => value < 0) ? "Pie charts require non-negative values. Use a bar or line chart for negative values."
                : kind == 2 && !selected[0].Values.Any(value => value > 0) ? "Pie charts need at least one positive value." : "";
            error.text = message; error.style.display = message.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            var count = selected.Sum(item => item.Values.Count(value => value.HasValue));
            summary.text = $"{Data.Labels.Length} {(Data.Counts ? "distinct values" : "rows")} · {count} values"
                + (Data.Skipped > 0 ? $" · {Data.Skipped} unsupported cells skipped" : "") + " · selection snapshot";
            if (frequencyData != null)
                summary.text = $"{selected[0].Values.Sum(value => value ?? 0)} cells · {Labels.Length} distinct values · value frequencies · selection snapshot";
            canvas.SetData(Labels, selected, kind, message.Length == 0);
            legend.itemsSource = message.Length > 0 ? Array.Empty<int>() : Enumerable.Range(0, kind == 2 ? Labels.Length : selected.Length).ToArray();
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
