using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Anvelop.Components.Editor
{
    internal enum ComponentTableOperation { Replace, Trim, Affix, Multiply, Add, Clamp, Round, Normalize, Randomize }

    internal static class ComponentTableOperations
    {
        internal sealed class Parameters
        {
            internal ComponentTableOperation Operation;
            internal string FirstText = "", SecondText = "";
            internal double FirstNumber = 1, SecondNumber = 100;
            internal int DecimalPlaces = 2;
            internal bool RoundByStep = true, NormalizeToPercentage;
            internal int Seed = Guid.NewGuid().GetHashCode();
        }

        internal sealed class Plan
        {
            internal readonly List<object> Before = new List<object>();
            internal readonly List<object> After = new List<object>();
            internal int Changed;
        }

        internal static bool IsText(ComponentTableOperation operation) => operation == ComponentTableOperation.Replace
            || operation == ComponentTableOperation.Trim || operation == ComponentTableOperation.Affix;
        internal static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        internal static bool Floating(object value) => value is float || value is double;

        internal static bool CanApply(ComponentsTableContext context, ComponentTableOperation operation) =>
            context.SelectedCells.Count > 0 && context.SelectedCells.All(cell => cell.CanEdit && cell.TryGetValue(out var value)
                && (IsText(operation) ? value is string : cell.TryGetNumber(out var number) && Finite(number)
                    && (operation != ComponentTableOperation.Normalize || Floating(value))));

        internal static string BuildPlan(ComponentsTableContext context, Parameters parameters, out Plan plan)
        {
            plan = new Plan();
            if (!CanApply(context, parameters.Operation)) return IsText(parameters.Operation)
                ? "Select editable text cells only. Shared or missing fields cannot be changed."
                : parameters.Operation == ComponentTableOperation.Normalize ? "Normalize requires editable float or double cells."
                : "Select editable numeric cells with finite values only. Shared or missing fields cannot be changed.";
            if (parameters.Operation == ComponentTableOperation.Replace && string.IsNullOrEmpty(parameters.FirstText)) return "Enter the text to find.";
            if (parameters.Operation == ComponentTableOperation.Affix && string.IsNullOrEmpty(parameters.FirstText) && string.IsNullOrEmpty(parameters.SecondText)) return "Enter a prefix or suffix.";
            if (!IsText(parameters.Operation) && (!Finite(parameters.FirstNumber) || !Finite(parameters.SecondNumber))) return "Parameters must be finite numbers.";
            if ((parameters.Operation == ComponentTableOperation.Clamp || parameters.Operation == ComponentTableOperation.Randomize)
                && parameters.FirstNumber > parameters.SecondNumber) return "Minimum must not exceed maximum.";
            if (parameters.Operation == ComponentTableOperation.Round && (parameters.RoundByStep ? parameters.FirstNumber <= 0 : parameters.DecimalPlaces < 0 || parameters.DecimalPlaces > 15))
                return "Use a positive step or 0–15 decimal places.";

            foreach (var cell in context.SelectedCells)
            {
                if (!cell.TryGetValue(out var value)) return "A selected field is no longer available.";
                plan.Before.Add(value);
            }
            var numbers = IsText(parameters.Operation) ? null : plan.Before.Select(Convert.ToDouble).ToArray();
            var minimum = numbers?.Min() ?? 0;
            var maximum = numbers?.Max() ?? 0;
            var sum = numbers?.Sum() ?? 0;
            if (parameters.Operation == ComponentTableOperation.Normalize)
            {
                if (parameters.NormalizeToPercentage && (minimum < 0 || sum <= 0 || !Finite(sum))) return "To make the sum 100%, use nonnegative values with a positive finite sum.";
                if (!parameters.NormalizeToPercentage && !Finite(maximum - minimum)) return "The value range is too large to normalize.";
            }
            var random = new Random(parameters.Seed);
            try
            {
                for (var index = 0; index < plan.Before.Count; index++)
                {
                    var before = plan.Before[index];
                    object after;
                    if (IsText(parameters.Operation))
                    {
                        var text = (string)before;
                        after = parameters.Operation == ComponentTableOperation.Trim ? text.Trim()
                            : parameters.Operation == ComponentTableOperation.Replace ? text.Replace(parameters.FirstText, parameters.SecondText ?? "")
                            : (parameters.FirstText ?? "") + text + (parameters.SecondText ?? "");
                    }
                    else
                    {
                        var value = numbers[index];
                        var integer = !Floating(before);
                        if (integer && Math.Abs(value) > 9007199254740991d) return "An integer is too large to transform without losing precision.";
                        var lower = integer ? Math.Ceiling(parameters.FirstNumber) : parameters.FirstNumber;
                        var upper = integer ? Math.Floor(parameters.SecondNumber) : parameters.SecondNumber;
                        if (integer && (parameters.Operation == ComponentTableOperation.Clamp || parameters.Operation == ComponentTableOperation.Randomize) && lower > upper)
                            return "The interval must contain a whole number for integer cells.";
                        switch (parameters.Operation)
                        {
                            case ComponentTableOperation.Multiply: value *= parameters.FirstNumber; break;
                            case ComponentTableOperation.Add: value += parameters.FirstNumber; break;
                            case ComponentTableOperation.Clamp: value = Math.Max(lower, Math.Min(upper, value)); break;
                            case ComponentTableOperation.Round:
                                value = parameters.RoundByStep ? Math.Round(value / parameters.FirstNumber, MidpointRounding.AwayFromZero) * parameters.FirstNumber
                                    : Math.Round(value, parameters.DecimalPlaces, MidpointRounding.AwayFromZero); break;
                            case ComponentTableOperation.Normalize:
                                value = parameters.NormalizeToPercentage ? value / sum * 100 : maximum == minimum ? 0 : (value - minimum) / (maximum - minimum); break;
                            case ComponentTableOperation.Randomize:
                                if (!Finite(upper - lower)) return "The random interval is too large.";
                                value = integer ? Math.Min(upper, lower + Math.Floor(random.NextDouble() * (upper - lower + 1)))
                                    : lower + random.NextDouble() * (upper - lower); break;
                        }
                        if (!Finite(value)) return "A result is outside the supported numeric range.";
                        if (integer)
                        {
                            value = Math.Round(value, MidpointRounding.AwayFromZero);
                            if (Math.Abs(value) > 9007199254740991d) return "An integer result is too large to represent precisely.";
                        }
                        after = Convert.ChangeType(value, before.GetType(), CultureInfo.InvariantCulture);
                        if (!Finite(Convert.ToDouble(after))) return "A result is outside its field's numeric range.";
                    }
                    plan.After.Add(after);
                    if (!Equals(before, after)) plan.Changed++;
                }
            }
            catch (OverflowException) { return "A result is outside its field's numeric range. No changes were applied."; }
            if (context.SelectedCells.All(cell => cell.IsAssetName))
            {
                var problem = ComponentTableAssetActions.BuildRenamePlan(context.SelectedCells.Select(cell => cell.Owner).ToArray(),
                    plan.After.Cast<string>().ToArray(), true, out var names);
                if (problem != null) return problem;
                plan.After.Clear(); plan.After.AddRange(names.Select(item => (object)item.After));
                plan.Changed = names.Count(item => item.Changed);
            }
            return null;
        }

        internal static string Apply(ComponentsTableContext context, Parameters parameters, out int changed)
        {
            changed = 0;
            var error = BuildPlan(context, parameters, out var plan);
            if (error != null || plan.Changed == 0) return error;
            var index = 0;
            error = context.SetSelectedValues(_ => plan.After[index++]);
            if (error == null) changed = plan.Changed;
            return error;
        }
    }
}
