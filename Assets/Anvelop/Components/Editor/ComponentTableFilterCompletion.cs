using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anvelop.Components.Editor
{
    /// <summary>
    /// Completion candidates for the table search box. The identifier at the caret
    /// decides what is offered: field names, the operators a field supports, or the
    /// values of enums and booleans. Matching is shared with the filter itself, so a
    /// suggestion is always a condition the table understands.
    /// </summary>
#if UNITY_6000_6_OR_NEWER
    // Fixed completion definitions are independent of the Play session.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static class ComponentTableFilterCompletion
    {
        private const int MaxSuggestions = 12;

        // The order operators are offered in; text operators come last.
        private static readonly string[] OrderedOperators = { ">", ">=", "<", "<=", "=", "!=", "~", "!~" };

        /// <summary>The text range a suggestion replaces, and the suggestions for it.</summary>
        internal readonly struct Completion
        {
            internal readonly int Start;
            internal readonly int End;
            internal readonly List<string> Items;
            internal Completion(int start, int end, List<string> items) { Start = start; End = end; Items = items; }
        }

        private readonly struct Column
        {
            internal readonly ComponentTableCell Field;
            internal readonly Type ComponentType;
            internal readonly string Path;
            internal readonly string Bare;
            internal readonly string Qualified;
            internal readonly Type FieldType;
            internal Column(ComponentTableCell field, string bare, string qualified, Type fieldType)
            { Field = field; ComponentType = field.ComponentType; Path = field.Path; Bare = bare; Qualified = qualified; FieldType = fieldType; }
        }

        internal static Completion Suggest(string query, int caret, IEnumerable<ComponentTableCell> fields)
        {
            var columns = Columns(fields);
            var text = query ?? string.Empty;
            var position = Mathf.Clamp(caret, 0, text.Length);
            var start = position;
            while (start > 0 && IsNameChar(text[start - 1])) start--;
            var end = position;
            while (end < text.Length && IsNameChar(text[end])) end++;
            var token = text.Substring(start, end - start);
            var before = text.Substring(0, start);
            // Inside a quoted value everything is literal text.
            if (InsideQuotes(before)) return new Completion(start, end, new List<string>());
            var trimmed = before.TrimEnd();
            var op = TrailingOperator(trimmed);
            List<string> items;
            if (op.Length > 0)
                items = Values(columns, trimmed.Substring(0, trimmed.Length - op.Length).TrimEnd(), token);
            else
            {
                items = null;
                if (token.Length == 0)
                {
                    // A complete field followed by a space is waiting for its operator.
                    var previous = LastWord(trimmed);
                    var matched = previous.Length == 0 ? new List<Column>() : Match(columns, previous);
                    if (matched.Count > 0) items = Operators(matched);
                }
                if (items == null) items = Names(columns, token);
            }
            return new Completion(start, end, items);
        }

        internal static string Describe(string item, IEnumerable<ComponentTableCell> fields)
        {
            if (item == ComponentTableFilter.MissingRequiredKeyword) return "Rows with missing required components";
            var matched = Match(Columns(fields), item);
            if (matched.Count == 0) return "Complete this condition";
            var labels = matched.Select(column => UnityEditor.ObjectNames.NicifyVariableName(column.ComponentType.Name)
                + " / " + UnityEditor.ObjectNames.NicifyVariableName(column.Path)).Distinct();
            return (matched.Count > 1 ? "Matches any of: " : "Filter: ") + string.Join("; ", labels);
        }

        private static List<Column> Columns(IEnumerable<ComponentTableCell> fields)
        {
            var columns = new List<Column>();
            if (fields == null) return columns;
            var comparable = fields.Where(field => field != null && !string.IsNullOrEmpty(field.Path) && field.ComponentType != null
                && AnyOperator(ComponentTableCells.FieldType(field))).ToList();
            foreach (var field in comparable)
            {
                if (field == null || string.IsNullOrEmpty(field.Path) || field.ComponentType == null) continue;
                // Only columns a condition can actually compare are worth suggesting.
                var fieldType = ComponentTableCells.FieldType(field);
                if (!AnyOperator(fieldType)) continue;
                var bare = ComponentTableFilter.FriendlyPath(field.Path);
                columns.Add(new Column(field, bare,
                    ComponentTableFilter.FriendlyComponentName(field.ComponentType, comparable) + "." + bare, fieldType));
            }
            return columns;
        }

        private static bool AnyOperator(Type type) => OrderedOperators.Any(op => ComponentTableFilter.Usable(type, op));

        private static List<Column> Match(List<Column> columns, string name)
        {
            var fields = ComponentTableFilter.MatchingFields(name, columns.Select(column => column.Field));
            return columns.Where(column => fields.Contains(column.Field)).ToList();
        }

        private static List<string> Names(List<Column> columns, string token)
        {
            var key = ComponentTableFilter.NormalizeName(token);
            var ranked = new List<(int Rank, int Qualified, string Text)>();
            Rank(ranked, ComponentTableFilter.MissingRequiredKeyword, key, 0);
            foreach (var column in columns)
            {
                Rank(ranked, column.Bare, key, 0);
                var alias = column.Qualified.Substring(0, column.Qualified.IndexOf('.'));
                var matched = Match(columns, alias);
                if (matched.Count == 1 && matched[0].Field == column.Field) Rank(ranked, alias, key, 1);
                Rank(ranked, column.Qualified, key, 2, column.ComponentType.Name + "." + column.Bare);
            }
            return ranked.OrderBy(item => item.Rank).ThenBy(item => item.Qualified)
                .ThenBy(item => item.Text, StringComparer.OrdinalIgnoreCase)
                .Select(item => item.Text).Distinct().Take(MaxSuggestions).ToList();
        }

        private static void Rank(List<(int Rank, int Qualified, string Text)> ranked, string text, string key, int qualified, string original = null)
        {
            var normalized = ComponentTableFilter.NormalizeName(text);
            var rank = key.Length == 0 ? 2 : normalized.StartsWith(key, StringComparison.Ordinal) ? 0
                : normalized.IndexOf(key, StringComparison.Ordinal) >= 0 ? 1 : -1;
            if (rank < 0 && original != null)
            {
                normalized = ComponentTableFilter.NormalizeName(original);
                rank = normalized.StartsWith(key, StringComparison.Ordinal) ? 0 : normalized.IndexOf(key, StringComparison.Ordinal) >= 0 ? 1 : -1;
            }
            if (rank >= 0) ranked.Add((rank, qualified, text));
        }

        private static List<string> Operators(List<Column> columns) => OrderedOperators
            .Where(op => columns.Any(column => ComponentTableFilter.Usable(column.FieldType, op)))
            .Select(op => op + " ").ToList();

        private static List<string> Values(List<Column> columns, string fieldName, string token)
        {
            if (fieldName.Length == 0) return new List<string>();
            var key = ComponentTableFilter.NormalizeName(token);
            var values = new List<string>();
            foreach (var column in Match(columns, fieldName))
            {
                if (column.FieldType == typeof(bool)) values.AddRange(new[] { "true", "false" });
                else if (column.FieldType != null && column.FieldType.IsEnum) values.AddRange(Enum.GetNames(column.FieldType));
            }
            return values.Distinct()
                .Where(value => key.Length == 0
                    || ComponentTableFilter.NormalizeName(value).StartsWith(key, StringComparison.Ordinal))
                .Take(MaxSuggestions).ToList();
        }

        private static bool IsNameChar(char character) =>
            char.IsLetterOrDigit(character) || character == '_' || character == '.' || character == '[' || character == ']' || character == ':';

        private static bool InsideQuotes(string text)
        {
            var single = false;
            var doubled = false;
            foreach (var character in text)
            {
                if (character == '\'') single = !single;
                else if (character == '"') doubled = !doubled;
            }
            return single || doubled;
        }

        private static string TrailingOperator(string text)
        {
            foreach (var op in new[] { ">=", "<=", "!=", "!~", "==", ">", "<", "=", "~" })
                if (text.EndsWith(op, StringComparison.Ordinal)) return op;
            return string.Empty;
        }

        private static string LastWord(string text)
        {
            var end = text.Length;
            var start = end;
            while (start > 0 && IsNameChar(text[start - 1])) start--;
            return text.Substring(start, end - start);
        }
    }
}
