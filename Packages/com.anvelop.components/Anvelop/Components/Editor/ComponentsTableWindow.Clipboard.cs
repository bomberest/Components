using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        private void ClipboardMessage(string message, LogType type = LogType.Log)
        {
            Log(message, type);
            var feedback = _tableFeedback.Q<HelpBox>("clipboardFeedback");
            if (feedback == null) { _tableFeedback.Clear(); feedback = new HelpBox("", HelpBoxMessageType.Info) { name = "clipboardFeedback" }; _tableFeedback.Add(feedback); }
            feedback.text = message; feedback.tooltip = message;
        }

        /// <summary>Export GUID-addressed TSV, shared by file and clipboard workflows.</summary>
        internal void ExportRows(bool selectionOnly, bool toFile = false, string filePath = null)
        {
            var rows = selectionOnly ? _visible.Where(_selected.Contains).ToList() : _visible.ToList();
            if (rows.Count == 0) { ClipboardMessage("There are no rows to export."); return; }
            try
            {
                var columns = VisibleFields();
                var localIds = rows.Any(asset => !AssetDatabase.IsMainAsset(asset))
                    || _assets.GroupBy(AssetGuid).Any(group => group.Count() > 1);
                var text = new StringBuilder("GUID\tAsset");
                if (localIds) text.Append("\tLocal ID");
                foreach (var column in columns) text.Append('\t').Append(EscapeCell(TsvColumnTitle(column)));
                foreach (var asset in rows)
                {
                    text.Append('\n').Append(AssetGuid(asset)).Append('\t').Append(EscapeCell(asset.name));
                    if (localIds) text.Append("\tid:").Append(AssetLocalId(asset).ToString(CultureInfo.InvariantCulture));
                    foreach (var column in columns)
                        text.Append('\t').Append(EscapeCell(ExportValue(new ComponentTableCell(asset, column.ComponentType, column.Path))));
                }
                if (toFile)
                {
                    filePath = filePath ?? EditorUtility.SaveFilePanel("Export TSV for Google Sheets", "", "Components", "tsv");
                    if (string.IsNullOrEmpty(filePath)) return;
                    File.WriteAllText(filePath, text.ToString(), new UTF8Encoding(false));
                }
                else EditorGUIUtility.systemCopyBuffer = text.ToString();
                ClipboardMessage($"Exported {rows.Count} {(selectionOnly ? "selected" : "visible")} rows as TSV to "
                    + (toFile ? filePath : "the clipboard") + ".");
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is InvalidOperationException)
            { ClipboardMessage("TSV export failed: " + error.Message, LogType.Error); }
        }

        /// <summary>Header text of a column, falling back to the component and field names.</summary>
        private string ColumnTitle(ComponentTableCell column)
        {
            var match = _table.columns.FirstOrDefault(item => item.name == column.ColumnKey);
            return match != null && !string.IsNullOrEmpty(match.title)
                ? match.title
                : column.ComponentType.Name + " · " + ObjectNames.NicifyVariableName(column.Path);
        }

        private string ExportValue(ComponentTableCell cell) => ComponentTableCells.Read(cell, _containerPath, property => TsvPropertyText(property, cell));

        private void CopyCells()
        {
            var origin = _activeCell ?? _selectedCells.FirstOrDefault();
            if (_selectedCells.Any(cell => !ComponentTableCells.CanSelect(cell, _containerPath)
                && ComponentTableClipboard.Source(cell, _containerPath) != null))
            {
                if (origin != null && _selectedCells.All(cell => cell.Owner == origin.Owner && cell.ComponentType == origin.ComponentType)) CopyComponent(origin, true);
                else ClipboardMessage("Select one shared component to copy its reference, or explicitly use Copy → Field values for this block.");
                return;
            }
            CopyCellValues();
        }

        private void PasteCells()
        {
            var payload = ComponentTableClipboard.Decode(EditorGUIUtility.systemCopyBuffer);
            var origin = _activeCell ?? _selectedCells.FirstOrDefault();
            if (payload != null && origin != null) PasteComponent(origin, payload.shared);
            else PasteCellValues();
        }

        private void CopyCellValues()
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
                    var value = ComponentTableCells.Read(cell, _containerPath, property =>
                    {
                        if (property == null || !ClipboardScalar(property)) return null;
                        if (property.propertyType == SerializedPropertyType.Enum)
                            return property.enumValueIndex >= 0 && property.enumValueIndex < property.enumNames.Length ? property.enumNames[property.enumValueIndex] : null;
                        return Convert.ToString(property.boxedValue, CultureInfo.InvariantCulture) ?? "";
                    });
                    if (value == null) { ClipboardMessage("Field-value copy supports numbers, strings, booleans and named enum values. Use Copy component for other types."); return; }
                    if (col > cols.Min()) text.Append('\t');
                    text.Append(EscapeCell(value));
                }
            }
            EditorGUIUtility.systemCopyBuffer = text.ToString();
            ClipboardMessage($"Copied {_selectedCells.Count} cells.");
        }

        private static bool ClipboardScalar(SerializedProperty property) =>
            property.propertyType == SerializedPropertyType.Integer || property.propertyType == SerializedPropertyType.Float
            || property.propertyType == SerializedPropertyType.String || property.propertyType == SerializedPropertyType.Boolean
            || property.propertyType == SerializedPropertyType.Enum;

        private void PasteCellValues()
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
