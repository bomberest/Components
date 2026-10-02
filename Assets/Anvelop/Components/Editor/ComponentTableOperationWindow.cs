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
    internal sealed class ComponentTableOperationWindow : EditorWindow
    {
        private ComponentsTableContext context;
        private ComponentTableOperations.Parameters parameters;
        private VisualElement previews;
        private Label summary;
        private Label previewCount;
        private Label error;
        private Button apply;
        private IVisualElementScheduledItem pendingPreview;

        internal static ComponentTableOperationWindow Open(ComponentsTableContext selection, ComponentTableOperation operation)
        {
            var window = CreateInstance<ComponentTableOperationWindow>();
            window.context = selection;
            window.parameters = new ComponentTableOperations.Parameters { Operation = operation };
            if (operation == ComponentTableOperation.Add || operation == ComponentTableOperation.Clamp || operation == ComponentTableOperation.Randomize) window.parameters.FirstNumber = 0;
            if (operation == ComponentTableOperation.Randomize) window.parameters.SecondNumber = 1;
            window.titleContent = new GUIContent(Title(operation));
            var text = ComponentTableOperations.IsText(operation);
            var width = text ? 600 : 520;
            var height = text || operation == ComponentTableOperation.Clamp || operation == ComponentTableOperation.Round || operation == ComponentTableOperation.Randomize ? 420 : 400;
            window.minSize = new Vector2(420, 280);
            var center = selection.Window != null ? selection.Window.position.center : EditorGUIUtility.GetMainWindowPosition().center;
            window.ShowUtility();
            window.position = new Rect(center.x - width / 2f, center.y - height / 2f, width, height);
            return window;
        }

        private static string Title(ComponentTableOperation operation) => operation == ComponentTableOperation.Replace ? "Replace text"
            : operation == ComponentTableOperation.Affix ? "Add prefix and suffix" : operation == ComponentTableOperation.Add ? "Add or subtract" : operation.ToString();

        private void OnEnable() { ComponentsTableThemes.Changed += ThemeChanged; AssemblyReloadEvents.beforeAssemblyReload += Close; }
        private void OnDisable() { pendingPreview?.Pause(); ComponentsTableThemes.Changed -= ThemeChanged; AssemblyReloadEvents.beforeAssemblyReload -= Close; }
        private void ThemeChanged() => ComponentsTableThemes.Apply(rootVisualElement);
        private void OnFocus() { if (apply != null) UpdatePreview(); }
        private void CloseOnEscape(KeyDownEvent evt) { if (evt.keyCode == KeyCode.Escape) { Close(); evt.StopPropagation(); } }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear(); ComponentsTableThemes.Apply(root);
            root.AddToClassList("acmp-table-window"); root.AddToClassList("acmp-operation-window");
            if (context == null || parameters == null) return;
            root.EnableInClassList("acmp-operation-text", ComponentTableOperations.IsText(parameters.Operation));
            root.UnregisterCallback<KeyDownEvent>(CloseOnEscape); root.RegisterCallback<KeyDownEvent>(CloseOnEscape);
            var header = new VisualElement(); header.AddToClassList("acmp-operation-header"); root.Add(header);
            header.Add(ComponentsEditorUI.Text(Title(parameters.Operation), "acmp-operation-title"));
            var assetNames = context.SelectedCells.All(cell => cell.IsAssetName);
            var selection = ComponentsEditorUI.Text(assetNames ? $"{context.SelectedCells.Count} selected asset names"
                : $"{context.SelectedCells.Count} selected {(ComponentTableOperations.IsText(parameters.Operation) ? "text" : "numeric")} cells", "acmp-muted");
            selection.tooltip = "Changes apply to the selection captured when this window opened."; header.Add(selection);
            var body = new ScrollView { name = "operationBody" }; body.AddToClassList("acmp-operation-body"); root.Add(body);
            body.contentContainer.AddToClassList("acmp-operation-content");
            var form = new VisualElement { name = "operationParameters" }; form.AddToClassList("acmp-operation-form"); body.Add(form);
            ConfigureInputs(form);
            if (assetNames) form.Add(ComponentsEditorUI.Text("File extensions stay unchanged. Conflicts receive (2), (3)…", "acmp-muted"));
            if (!ComponentTableOperations.IsText(parameters.Operation) && context.SelectedCells.Any(cell => cell.TryGetValue(out var value) && !ComponentTableOperations.Floating(value)))
            {
                var hint = ComponentsEditorUI.Text("Integer cells round to whole numbers.", "acmp-muted");
                hint.tooltip = "Halves round away from zero. Clamp and Randomize keep whole numbers inside the interval."; form.Add(hint);
            }
            error = ComponentsEditorUI.Text("", "acmp-operation-error"); error.name = "operationError"; body.Add(error);
            var previewHeader = new VisualElement(); previewHeader.AddToClassList("acmp-operation-preview-heading"); body.Add(previewHeader);
            previewHeader.Add(ComponentsEditorUI.Text("Preview", "acmp-section-title"));
            previewCount = ComponentsEditorUI.Text("", "acmp-muted"); previewHeader.Add(previewCount);
            if (parameters.Operation == ComponentTableOperation.Randomize)
            {
                var reroll = ComponentsEditorUI.Button("Reroll", () => { parameters.Seed = Guid.NewGuid().GetHashCode(); UpdatePreview(); });
                reroll.name = "operationReroll"; reroll.tooltip = "Generate another preview. Apply uses these same random values."; previewHeader.Add(reroll);
            }
            var columns = new VisualElement(); columns.AddToClassList("acmp-operation-columns"); body.Add(columns);
            columns.Add(ColumnLabel("Asset", "acmp-operation-owner"));
            columns.Add(ColumnLabel("Before", "acmp-operation-value")); columns.Add(ColumnLabel("After", "acmp-operation-value"));
            previews = new VisualElement { name = "operationPreviews" }; body.Add(previews);
            var footer = new VisualElement(); footer.AddToClassList("acmp-operation-footer"); root.Add(footer);
            summary = ComponentsEditorUI.Text("", "acmp-muted"); summary.name = "operationSummary"; footer.Add(summary);
            footer.Add(ComponentsEditorUI.Button("Cancel", Close));
            apply = ComponentsEditorUI.Button("Apply", Apply, true); apply.name = "operationApply"; footer.Add(apply);
            UpdatePreview();
        }

        private void ConfigureInputs(VisualElement form)
        {
            switch (parameters.Operation)
            {
                case ComponentTableOperation.Replace:
                    AddText(form, "Find", "operationFind", true); AddText(form, "Replace with", "operationReplacement", false);
                    form.Add(ComponentsEditorUI.Text("Case-sensitive. Empty replacement removes matches.", "acmp-muted")); break;
                case ComponentTableOperation.Affix:
                    AddText(form, "Prefix", "operationPrefix", true); AddText(form, "Suffix", "operationSuffix", false); break;
                case ComponentTableOperation.Multiply:
                    AddNumber(form, "Factor", "operationFactor", true);
                    form.Add(ComponentsEditorUI.Text("1.15 → +15%   ·   0.85 → −15%", "acmp-muted")); break;
                case ComponentTableOperation.Add:
                    AddNumber(form, "Amount", "operationAmount", true);
                    form.Add(ComponentsEditorUI.Text("Use a negative amount to subtract.", "acmp-muted")); break;
                case ComponentTableOperation.Clamp:
                case ComponentTableOperation.Randomize:
                    AddNumber(form, "Minimum", "operationMinimum", true); AddNumber(form, "Maximum", "operationMaximum", false);
                    if (parameters.Operation == ComponentTableOperation.Randomize)
                    {
                        form.Add(ComponentsEditorUI.Text("Apply uses the values in this preview.", "acmp-muted"));
                    }
                    break;
                case ComponentTableOperation.Round:
                    var step = AddNumber(form, "Step", "operationStep", true);
                    var digits = new IntegerField("Decimal places") { name = "operationDigits", value = parameters.DecimalPlaces, isDelayed = true };
                    digits.AddToClassList("acmp-operation-number");
                    digits.RegisterValueChangedCallback(evt => { parameters.DecimalPlaces = evt.newValue; QueuePreview(); }); form.Add(digits);
                    var mode = new PopupField<string>("Mode", new List<string> { "Step", "Decimal places" }, parameters.RoundByStep ? 0 : 1) { name = "operationRoundMode" };
                    mode.AddToClassList("acmp-operation-number");
                    void Visibility() { step.EnableInClassList("acmp-hidden", !parameters.RoundByStep); digits.EnableInClassList("acmp-hidden", parameters.RoundByStep); }
                    mode.RegisterValueChangedCallback(evt => { parameters.RoundByStep = evt.newValue == "Step"; Visibility(); QueuePreview(); });
                    form.Insert(0, mode); Visibility(); break;
                case ComponentTableOperation.Normalize:
                    var normalize = new PopupField<string>("Mode", new List<string> { "Range 0–1", "Sum 100%" }, parameters.NormalizeToPercentage ? 1 : 0) { name = "operationNormalizeMode" };
                    normalize.AddToClassList("acmp-operation-number");
                    normalize.tooltip = "Float/double only. Equal values become 0 in range mode. Sum 100% requires nonnegative values with a positive total.";
                    normalize.RegisterValueChangedCallback(evt => { parameters.NormalizeToPercentage = evt.newValue == "Sum 100%"; QueuePreview(); }); form.Add(normalize);
                    form.Add(ComponentsEditorUI.Text("Range: min → 0, max → 1. Sum: total → 100%.", "acmp-muted")); break;
            }
        }

        private void AddText(VisualElement form, string label, string name, bool first)
        {
            var field = new TextField(label) { name = name, value = first ? parameters.FirstText : parameters.SecondText };
            field.RegisterValueChangedCallback(evt => { if (first) parameters.FirstText = evt.newValue; else parameters.SecondText = evt.newValue; QueuePreview(); }); form.Add(field);
        }

        private DoubleField AddNumber(VisualElement form, string label, string name, bool first)
        {
            var field = new DoubleField(label) { name = name, value = first ? parameters.FirstNumber : parameters.SecondNumber, isDelayed = true };
            field.AddToClassList("acmp-operation-number");
            field.RegisterValueChangedCallback(evt => { if (first) parameters.FirstNumber = evt.newValue; else parameters.SecondNumber = evt.newValue; QueuePreview(); }); form.Add(field); return field;
        }

        private void QueuePreview()
        {
            pendingPreview?.Pause();
            pendingPreview = rootVisualElement.schedule.Execute(UpdatePreview);
            pendingPreview.ExecuteLater(100);
        }

        private void UpdatePreview()
        {
            var problem = ComponentTableOperations.BuildPlan(context, parameters, out var plan);
            error.text = problem ?? ""; error.EnableInClassList("acmp-hidden", problem == null);
            apply.SetEnabled(problem == null && plan.Changed > 0);
            summary.text = problem == null ? plan.Changed == 0 ? "No changes" : $"{plan.Changed} of {context.SelectedCells.Count} will change" : "Check parameters";
            summary.tooltip = summary.text;
            previewCount.text = problem != null ? "" : plan.Before.Count > 3 ? $"First 3 of {plan.Before.Count}" : $"{plan.Before.Count} cells";
            previews.Clear(); if (problem != null) return;
            for (var index = 0; index < Math.Min(3, plan.Before.Count); index++)
            {
                var row = new VisualElement(); row.AddToClassList("acmp-operation-preview");
                row.EnableInClassList("acmp-operation-preview-alternate", index % 2 == 1); previews.Add(row);
                var cell = context.SelectedCells[index];
                var owner = new VisualElement(); owner.AddToClassList("acmp-operation-owner"); row.Add(owner);
                var name = ComponentsEditorUI.Text(cell.Owner.name); name.tooltip = cell.Owner.name; owner.Add(name);
                var field = ComponentsEditorUI.Text(cell.IsAssetName ? AssetDatabase.GetAssetPath(cell.Owner)
                    : ObjectNames.NicifyVariableName(cell.ComponentType.Name) + " · " + ObjectNames.NicifyVariableName(cell.PropertyPath), "acmp-muted");
                field.tooltip = field.text; owner.Add(field);
                row.Add(PreviewValue(plan.Before[index], false)); row.Add(PreviewValue(plan.After[index], !Equals(plan.Before[index], plan.After[index])));
            }
        }

        private static Label ColumnLabel(string text, string className)
        {
            var label = ComponentsEditorUI.Text(text, "acmp-muted"); label.AddToClassList(className); return label;
        }

        private static Label PreviewValue(object value, bool changed)
        {
            var text = value is string str ? str : value is IFormattable number ? number.ToString("G8", CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture);
            var label = ComponentsEditorUI.Text(text.Length == 0 ? "(empty)" : text, "acmp-operation-value");
            label.enableRichText = false; label.focusable = true; label.selection.isSelectable = true;
            label.tooltip = Convert.ToString(value, CultureInfo.InvariantCulture);
            label.EnableInClassList("acmp-operation-value-changed", changed); return label;
        }

        private void Apply()
        {
            var problem = ComponentTableOperations.Apply(context, parameters, out var changed);
            context.ShowConsole(); context.Log(problem ?? $"{Title(parameters.Operation)}: updated {changed} cells.", problem == null ? LogType.Log : LogType.Warning);
            if (problem == null) Close();
            else { UpdatePreview(); error.text = problem; error.EnableInClassList("acmp-hidden", false); }
        }
    }
}
