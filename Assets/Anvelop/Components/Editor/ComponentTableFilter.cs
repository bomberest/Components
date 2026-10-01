using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    /// <summary>
    /// Compiles the table search box into plain words plus value conditions such as
    /// "amount > 20", "ammo.amount &lt;= 3", "title ~ gun" or "prefab = Gun". Every
    /// word and every condition must match, exactly like the previous word-only search.
    /// </summary>
    internal sealed class ComponentTableFilter
    {
        internal const string MissingRequiredKeyword = "is:missing";
        private static readonly Regex MissingRequiredPattern = new Regex(@"(?<!\S)is:missing(?!\S)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        internal bool MissingRequiredOnly { get; private set; }
        private Predicate<Object> _missingRequired;

        private static IEnumerable<Match> MissingRequiredTokens(string query)
        {
            var conditions = ConditionPattern.Matches(query).Cast<Match>().ToArray();
            foreach (Match token in MissingRequiredPattern.Matches(query))
                if (!conditions.Any(condition => token.Index >= condition.Index && token.Index < condition.Index + condition.Length))
                    yield return token;
        }

        internal static bool HasMissingRequiredFilter(string query) => MissingRequiredTokens(query ?? "").Any();

        internal static string AddMissingRequiredFilter(string query)
        {
            var text = query ?? "";
            return HasMissingRequiredFilter(text) ? text : (text.TrimEnd() + " " + MissingRequiredKeyword).TrimStart();
        }

        // A field path is anything a column key can hold, so dots and brackets are
        // part of the name while the operator and the value follow it. Values may be
        // quoted to keep spaces. "==" is accepted as a friendlier spelling of "=".
        private static readonly Regex ConditionPattern = new Regex(
            @"(?<field>[A-Za-z_][A-Za-z0-9_.\[\]]*)\s*(?<op>>=|<=|!=|!~|==|>|<|=|~)\s*(?<value>""[^""]*""|'[^']*'|[^\s]+)",
            RegexOptions.Compiled);

        private readonly List<string> _words = new List<string>();
        private readonly List<Condition> _conditions = new List<Condition>();
        private readonly List<string> _problems = new List<string>();
        private readonly HashSet<string> _reported = new HashSet<string>();
        private readonly string _containerPath;

        private ComponentTableFilter(string containerPath) { _containerPath = containerPath; }

        /// <summary>Fields that resolved to no column, or cannot be compared this way.</summary>
        internal string Problems => string.Join(" · ", _problems);

        /// <summary>A table column the query can name: component type, field path and its declared type.</summary>
        private readonly struct Column
        {
            internal readonly ComponentTableCell Field;
            internal readonly Type ComponentType;
            internal readonly string Path;
            internal readonly Type FieldType;
            internal Column(ComponentTableCell field, Type fieldType)
            { Field = field; ComponentType = field.ComponentType; Path = field.Path; FieldType = fieldType; }
        }

        internal static ComponentTableFilter Compile(string query, string containerPath, IEnumerable<ComponentTableCell> fields, Predicate<Object> missingRequired = null)
        {
            var filter = new ComponentTableFilter(containerPath);
            var text = query ?? string.Empty;
            var consumed = new bool[text.Length];
            filter._missingRequired = missingRequired;
            foreach (var token in MissingRequiredTokens(text))
            {
                filter.MissingRequiredOnly = true;
                for (var index = token.Index; index < token.Index + token.Length; index++) consumed[index] = true;
            }
            var candidates = fields.Where(field => field != null && !string.IsNullOrEmpty(field.Path))
                .Select(field => new Column(field, ComponentTableCells.FieldType(field)))
                .Where(column => column.ComponentType != null).ToList();
            foreach (Match match in ConditionPattern.Matches(text))
            {
                var name = match.Groups["field"].Value;
                var op = match.Groups["op"].Value;
                if (op == "==") op = "=";
                var literal = Unquote(match.Groups["value"].Value);
                for (var index = match.Index; index < match.Index + match.Length; index++) consumed[index] = true;
                var targets = Resolve(name, candidates);
                if (targets.Count == 0)
                {
                    filter.Problem("unknown field: " + name);
                    continue;
                }
                var usable = targets.Where(target => Usable(target.FieldType, op)).ToList();
                if (usable.Count == 0)
                {
                    filter.Problem("cannot compare: " + Label(targets[0]));
                    continue;
                }
                filter._conditions.Add(new Condition(usable, op, literal));
            }
            var rest = new StringBuilder(text.Length);
            for (var index = 0; index < text.Length; index++) rest.Append(consumed[index] ? ' ' : text[index]);
            foreach (var word in rest.ToString().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                filter._words.Add(word);
            return filter;
        }

        /// <summary>True when the asset matches every word and every value condition.</summary>
        internal bool Matches(Object asset, string assetPath)
        {
            if (MissingRequiredOnly && (_missingRequired == null || !_missingRequired(asset))) return false;
            if (_words.Count == 0 && _conditions.Count == 0) return true;
            var haystack = asset.name + " " + assetPath;
            string guid = null;
            foreach (var word in _words)
            {
                if (haystack.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (guid == null) guid = AssetDatabase.AssetPathToGUID(assetPath);
                if (guid.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0) return false;
            }
            if (_conditions.Count == 0) return true;
            using (var serialized = new SerializedObject(asset))
            {
                var container = ComponentRequirementsValidator.FindContainer(serialized, _containerPath);
                if (container == null) return false;
                foreach (var condition in _conditions)
                    if (!condition.Matches(container, _containerPath, this)) return false;
            }
            return true;
        }

        // A condition holds when any column it names satisfies it, so the unqualified
        // form "amount > 20" covers every component that owns that field name.
        private sealed class Condition
        {
            private readonly List<Column> _targets;
            private readonly string _operator;
            private readonly string _literal;

            internal Condition(List<Column> targets, string op, string literal)
            { _targets = targets; _operator = op; _literal = literal; }

            internal bool Matches(SerializedProperty container, string containerPath, ComponentTableFilter filter)
            {
                foreach (var target in _targets)
                {
                    var element = ComponentEditorOperations.Find(container, target.ComponentType);
                    if (element == null) continue;
                    var raw = element.managedReferenceValue as IComponent;
                    if (raw == null) continue;
                    // Shared components show the resolved value, so the filter uses it too.
                    if (raw is SharedComponentReference reference)
                    {
                        if (reference.Source == null || reference.Value == null) continue;
                        using (var source = new SerializedObject(reference.Source))
                        {
                            var sourceContainer = ComponentRequirementsValidator.FindContainer(source, containerPath);
                            var sourceElement = sourceContainer == null ? null
                                : ComponentEditorOperations.Find(sourceContainer, target.ComponentType);
                            if (sourceElement != null && filter.Compare(sourceElement.FindPropertyRelative(target.Path), _operator, _literal))
                                return true;
                        }
                        continue;
                    }
                    if (filter.Compare(element.FindPropertyRelative(target.Path), _operator, _literal)) return true;
                }
                return false;
            }
        }

        private bool Compare(SerializedProperty property, string op, string literal)
        {
            if (property == null) return false;
            switch (property.propertyType)
            {
                case SerializedPropertyType.Integer: return CompareNumber(property.longValue, op, literal);
                case SerializedPropertyType.Float: return CompareNumber(property.doubleValue, op, literal);
                case SerializedPropertyType.Boolean: return CompareBoolean(property.boolValue, op, literal);
                case SerializedPropertyType.String: return CompareText(property.stringValue, op, literal, false);
                case SerializedPropertyType.Character: return CompareText(property.intValue.ToString(CultureInfo.InvariantCulture), op, literal, false);
                case SerializedPropertyType.Enum: return CompareEnum(property.enumValueIndex, property.enumDisplayNames, property.enumNames, property.intValue, op, literal);
                case SerializedPropertyType.ObjectReference: return CompareReference(property.objectReferenceValue, op, literal);
                case SerializedPropertyType.LayerMask: return CompareNumber(property.intValue, op, literal);
                default: return false;
            }
        }

        private static bool CompareNumber(double value, string op, string literal)
        {
            if (!TryNumber(literal, out var expected)) return false;
            switch (op)
            {
                case ">": return value > expected;
                case ">=": return value >= expected;
                case "<": return value < expected;
                case "<=": return value <= expected;
                // Floats round-trip through text, so equality gets a relative tolerance.
                case "=": return Math.Abs(value - expected) <= 1e-6 * Math.Max(1, Math.Max(Math.Abs(value), Math.Abs(expected)));
                case "!=": return Math.Abs(value - expected) > 1e-6 * Math.Max(1, Math.Max(Math.Abs(value), Math.Abs(expected)));
                default: return false;
            }
        }

        private static bool CompareBoolean(bool value, string op, string literal)
        {
            if (!TryBoolean(literal, out var expected)) return false;
            if (op == "=") return value == expected;
            if (op == "!=") return value != expected;
            return false;
        }

        private static bool CompareEnum(int index, string[] displayNames, string[] names, int numeric, string op, string literal)
        {
            var text = index >= 0 && displayNames != null && index < displayNames.Length ? displayNames[index]
                : index >= 0 && names != null && index < names.Length ? names[index]
                : numeric.ToString(CultureInfo.InvariantCulture);
            switch (op)
            {
                // Names are matched ignoring case, spaces and underscores.
                case "=": return CompareText(text, "=", literal, true) || CompareNumber(numeric, "=", literal);
                case "!=": return !(CompareText(text, "=", literal, true) || CompareNumber(numeric, "=", literal));
                default: return CompareNumber(numeric, op, literal);
            }
        }

        private static bool CompareReference(Object reference, string op, string literal)
        {
            if (reference == null) return false;
            var path = AssetDatabase.GetAssetPath(reference);
            switch (op)
            {
                case "=": return CompareText(reference.name, "=", literal, false) || CompareText(path, "=", literal, false);
                case "!=": return !(CompareText(reference.name, "=", literal, false) || CompareText(path, "=", literal, false));
                case "~": return CompareText(reference.name, "~", literal, false) || CompareText(path, "~", literal, false);
                case "!~": return !(CompareText(reference.name, "~", literal, false) || CompareText(path, "~", literal, false));
                default: return false;
            }
        }

        private static bool CompareText(string text, string op, string literal, bool normalize)
        {
            var left = normalize ? NormalizeName(text) : text ?? string.Empty;
            var right = normalize ? NormalizeName(literal) : literal;
            switch (op)
            {
                case "=": return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
                case "!=": return !string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
                case "~": return left.IndexOf(right, StringComparison.OrdinalIgnoreCase) >= 0;
                case "!~": return left.IndexOf(right, StringComparison.OrdinalIgnoreCase) < 0;
                default: return false;
            }
        }

        private static List<Column> Resolve(string name, List<Column> candidates)
        {
            var fields = MatchingFields(name, candidates.Select(column => column.Field));
            return candidates.Where(column => fields.Contains(column.Field)).ToList();
        }

        internal static List<ComponentTableCell> MatchingFields(string name, IEnumerable<ComponentTableCell> fields)
        {
            var candidates = fields.ToList();
            var matched = candidates.Where(field => FieldMatches(name, field.ComponentType, field.Path)).ToList();
            if (matched.Count > 0) return matched;
            candidates = candidates.Where(field => Usable(ComponentTableCells.FieldType(field), "=")).ToList();
            var dot = name.IndexOf('.');
            var componentName = NormalizeName(dot < 0 ? name : name.Substring(0, dot));
            var types = candidates.Select(field => field.ComponentType).Distinct().Where(type =>
                NormalizeName(type.Name) == componentName || ComponentStem(type) == componentName || ComponentName(type) == componentName).ToList();
            if (types.Count != 1) return matched;
            var componentFields = candidates.Where(field => field.ComponentType == types[0]).ToList();
            if (dot < 0) return componentFields.Count == 1 ? componentFields : matched;
            var path = name.Substring(dot + 1);
            return componentFields.Where(field => NormalizeName(field.Path) == NormalizeName(path)).ToList();
        }

        internal static string FriendlyPath(string path) => string.Join(".", path.Split('.').Select(part => part.TrimStart('_'))).ToLowerInvariant();

        private static string ComponentName(Type type) => NormalizeName(ObjectNames.NicifyVariableName(type.Name).Split(' ')[0]);

        private static string ComponentStem(Type type) => NormalizeName(type.Name.EndsWith("Component", StringComparison.Ordinal)
            ? type.Name.Substring(0, type.Name.Length - "Component".Length) : type.Name);

        internal static string FriendlyComponentName(Type type, IEnumerable<ComponentTableCell> fields)
        {
            var shortName = ComponentName(type);
            var types = fields.Select(field => field.ComponentType).Distinct().ToList();
            if (types.Count(candidate => ComponentName(candidate) == shortName || ComponentStem(candidate) == shortName || NormalizeName(candidate.Name) == shortName) == 1)
                return shortName;
            var stem = ComponentStem(type);
            return types.Count(candidate => ComponentStem(candidate) == stem || ComponentName(candidate) == stem || NormalizeName(candidate.Name) == stem) == 1
                ? stem : type.FullName.Replace('+', '.').ToLowerInvariant();
        }

        /// <summary>
        /// True when a field name addresses this column. Names ignore case, dots and
        /// underscores, so "amount", "Ammo Amount" and "samples.ammo.amount" all work.
        /// </summary>
        internal static bool FieldMatches(string name, Type componentType, string path)
        {
            if (componentType == null || string.IsNullOrEmpty(name)) return false;
            var key = NormalizeName(name);
            if (key.Length == 0) return false;
            if (NormalizeName(path) == key) return true;
            if (name.IndexOf('.') < 0) return false;
            return NormalizeName(componentType.Name + "." + path).EndsWith(key, StringComparison.Ordinal)
                || NormalizeName(componentType.FullName + "." + path).EndsWith(key, StringComparison.Ordinal);
        }

        /// <summary>True when this operator can be applied to a field of the given type.</summary>
        internal static bool Usable(Type type, string op)
        {
            if (type == null) return false;
            if (type.IsEnum) return op != "~" && op != "!~";
            if (type == typeof(bool)) return op == "=" || op == "!=";
            if (type == typeof(LayerMask)) return op != "~" && op != "!~";
            if (type == typeof(string) || type == typeof(char) || typeof(Object).IsAssignableFrom(type))
                return op == "=" || op == "!=" || op == "~" || op == "!~";
            switch (Type.GetTypeCode(type))
            {
                case TypeCode.Byte: case TypeCode.SByte: case TypeCode.Int16: case TypeCode.UInt16:
                case TypeCode.Int32: case TypeCode.UInt32: case TypeCode.Int64: case TypeCode.UInt64:
                case TypeCode.Single: case TypeCode.Double: case TypeCode.Decimal:
                    return op != "~" && op != "!~";
                default: return false;
            }
        }

        private static bool TryNumber(string literal, out double value)
        {
            if (double.TryParse(literal, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out value)) return true;
            return double.TryParse(literal, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
        }

        private static bool TryBoolean(string literal, out bool value)
        {
            if (bool.TryParse(literal, out value)) return true;
            if (literal == "1") { value = true; return true; }
            if (literal == "0") { value = false; return true; }
            value = false;
            return false;
        }

        private static string Unquote(string value)
        {
            if (value.Length >= 2 && (value[0] == '"' && value[value.Length - 1] == '"' || value[0] == '\'' && value[value.Length - 1] == '\''))
                return value.Substring(1, value.Length - 2);
            return value.Trim('"', '\'');
        }

        internal static string NormalizeName(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var normalized = new StringBuilder(value.Length);
            foreach (var character in value)
                if (char.IsLetterOrDigit(character)) normalized.Append(char.ToLowerInvariant(character));
            return normalized.ToString();
        }

        private static string Label(Column column) =>
            ObjectNames.NicifyVariableName(column.ComponentType.Name) + "." + ObjectNames.NicifyVariableName(column.Path ?? "");

        private void Problem(string message)
        {
            if (_reported.Add(message)) _problems.Add(message);
        }
    }
}
