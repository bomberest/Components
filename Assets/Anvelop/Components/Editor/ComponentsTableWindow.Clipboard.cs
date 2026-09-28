using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        private void ClipboardMessage(string message)
        {
            var feedback = _tableFeedback.Q<HelpBox>("clipboardFeedback");
            if (feedback == null) { _tableFeedback.Clear(); feedback = new HelpBox("", HelpBoxMessageType.Info) { name = "clipboardFeedback" }; _tableFeedback.Add(feedback); }
            feedback.text = message;
        }

        private void CopyCells()
        {
            if (_selectedCells.Count == 0) return;
            var columns = VisibleFields();
            var rows = _selectedCells.Select(cell => _visible.IndexOf(cell.Owner)).ToArray();
            var cols = _selectedCells.Select(cell => columns.FindIndex(column => column.ColumnKey == cell.ColumnKey)).ToArray();
            var text = new StringBuilder();
            for (var row = rows.Min(); row <= rows.Max(); row++)
            {
                if (row > rows.Min()) text.Append('\n');
                for (var col = cols.Min(); col <= cols.Max(); col++)
                {
                    var field = columns[col];
                    var cell = new ComponentTableCell(_visible[row], field.ComponentType, field.Path);
                    if (_selectedCells.All(selected => selected.Key != cell.Key))
                    { ClipboardMessage("Copy requires a rectangular selection without gaps."); return; }
                    using (var serialized = new SerializedObject(cell.Owner))
                    {
                        var property = ComponentTableCells.Find(serialized, _containerPath, cell);
                        if (property == null || !ClipboardScalar(property))
                        { ClipboardMessage("Copy supports numbers, strings, booleans and enums."); return; }
                        if (property.propertyType == SerializedPropertyType.Enum && (property.enumValueIndex < 0 || property.enumValueIndex >= property.enumNames.Length))
                        { ClipboardMessage("Copy requires a named enum value; combined flags are not supported."); return; }
                        var value = property.propertyType == SerializedPropertyType.Enum
                            ? property.enumNames[property.enumValueIndex]
                            : Convert.ToString(property.boxedValue, CultureInfo.InvariantCulture);
                        if (col > cols.Min()) text.Append('\t');
                        text.Append(EscapeCell(value ?? ""));
                    }
                }
            }
            EditorGUIUtility.systemCopyBuffer = text.ToString();
            ClipboardMessage($"Copied {_selectedCells.Count} cells.");
        }

        private static bool ClipboardScalar(SerializedProperty property) =>
            property.propertyType == SerializedPropertyType.Integer || property.propertyType == SerializedPropertyType.Float
            || property.propertyType == SerializedPropertyType.String || property.propertyType == SerializedPropertyType.Boolean
            || property.propertyType == SerializedPropertyType.Enum;

        private void PasteCells()
        {
            if (_selectedCells.Count == 0) return;
            try
            {
                var data = ParseCells(EditorGUIUtility.systemCopyBuffer);
                var cells = new List<ComponentTableCell>(); var texts = new List<string>();
                if (data.Count == 1 && data[0].Count == 1)
                { cells.AddRange(_selectedCells); texts.AddRange(Enumerable.Repeat(data[0][0], cells.Count)); }
                else
                {
                    var columns = VisibleFields();
                    var anchor = _cellAnchor ?? _selectedCells[0];
                    var x = columns.FindIndex(column => column.ColumnKey == anchor.ColumnKey);
                    var y = _visible.IndexOf(anchor.Owner);
                    if (x < 0 || y < 0 || y + data.Count > _visible.Count || x + data[0].Count > columns.Count)
                        throw new InvalidOperationException("The pasted block extends beyond the visible table.");
                    for (var row = 0; row < data.Count; row++)
                        for (var col = 0; col < data[row].Count; col++)
                        {
                            var field = columns[x + col];
                            cells.Add(new ComponentTableCell(_visible[y + row], field.ComponentType, field.Path));
                            texts.Add(data[row][col]);
                        }
                }
                var values = new List<object>(); var types = new List<string>();
                for (var i = 0; i < cells.Count; i++)
                    using (var serialized = new SerializedObject(cells[i].Owner))
                    {
                        var property = ComponentTableCells.Find(serialized, _containerPath, cells[i]);
                        if (!ComponentTableCells.CanSelect(cells[i], _containerPath) || property == null || !ClipboardScalar(property))
                            throw new InvalidOperationException("The pasted block contains a missing, linked, read-only or unsupported field.");
                        types.Add(ComponentTableCells.Compatibility(cells[i], property));
                        if (property.propertyType == SerializedPropertyType.String) values.Add(texts[i]);
                        else if (property.propertyType == SerializedPropertyType.Enum)
                        {
                            var index = Array.IndexOf(property.enumNames, texts[i]);
                            if (index < 0) throw new FormatException("Use the exact enum name for " + property.displayName + ".");
                            property.enumValueIndex = index;
                            values.Add(property.boxedValue);
                        }
                        else values.Add(Convert.ChangeType(texts[i], property.boxedValue.GetType(), CultureInfo.InvariantCulture));
                    }
                var error = ComponentTableCells.ApplyValues(cells, _containerPath, values, types);
                if (error != null) { ClipboardMessage(error); return; }
                _selectedCells = cells; UpdateCellSelection();
                ClipboardMessage($"Pasted {cells.Count} cells. Undo is available."); QueueRefresh(false);
            }
            catch (Exception error) when (error is FormatException || error is OverflowException || error is InvalidOperationException)
            { ClipboardMessage(error.Message + " No changes were applied."); }
        }

        private static string EscapeCell(string value) => value.IndexOfAny(new[] { '\t', '\n', '\r', '"' }) >= 0
            ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;

        internal static List<List<string>> ParseCells(string text)
        {
            var result = new List<List<string>>(); var row = new List<string>(); var value = new StringBuilder();
            var quoted = false;
            for (var i = 0; i < text.Length; i++)
            {
                var ch = text[i];
                if (ch == '"' && (quoted || value.Length == 0))
                {
                    if (quoted && i + 1 < text.Length && text[i + 1] == '"') { value.Append('"'); i++; }
                    else quoted = !quoted;
                }
                else if (!quoted && (ch == '\t' || ch == '\r' || ch == '\n'))
                {
                    row.Add(value.ToString()); value.Clear();
                    if (ch != '\t')
                    {
                        result.Add(row); row = new List<string>();
                        if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    }
                }
                else value.Append(ch);
            }
            if (quoted) throw new FormatException("Unclosed quote in clipboard text.");
            if (value.Length > 0 || row.Count > 0 || result.Count == 0) { row.Add(value.ToString()); result.Add(row); }
            if (result.Any(line => line.Count != result[0].Count)) throw new FormatException("Clipboard rows have different widths.");
            return result;
        }
    }
}
