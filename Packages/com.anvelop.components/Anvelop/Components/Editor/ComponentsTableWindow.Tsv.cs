using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        private static string AssetGuid(Object asset) => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));
        private static long AssetLocalId(Object asset) => AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string _, out long id) ? id : 0;

        private string TsvColumnTitle(ComponentTableCell column)
        {
            var title = ColumnTitle(column);
            return _columnFields.Values.Count(other => string.Equals(ColumnTitle(other), title, StringComparison.OrdinalIgnoreCase)) > 1
                || new[] { "GUID", "Asset", "Local ID" }.Contains(title, StringComparer.OrdinalIgnoreCase)
                ? title + " [" + column.ColumnKey + "]" : title;
        }

        private static string TsvPropertyText(SerializedProperty property, ComponentTableCell cell)
        {
            if (!TsvSupported(property)) return "";
            try
            {
                if (property.propertyType == SerializedPropertyType.ObjectReference)
                {
                    var asset = property.objectReferenceValue;
                    if (asset == null) return "";
                    return AssetGuid(asset);
                }
                var value = property.boxedValue;
                if (value == null) return "";
                if (property.propertyType == SerializedPropertyType.Enum)
                    return Enum.ToObject(ComponentTableCells.FieldType(cell), value).ToString();
                if (property.propertyType == SerializedPropertyType.Character)
                    return ((char)property.intValue).ToString();
                if (property.propertyType == SerializedPropertyType.LayerMask)
                    return property.intValue.ToString(CultureInfo.InvariantCulture);
                return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            }
            catch (InvalidOperationException) { return ""; }
            catch (NotSupportedException) { return ""; }
        }

        private static bool TsvSupported(SerializedProperty property) => property != null
            && (ClipboardScalar(property) || property.propertyType == SerializedPropertyType.Character
                || property.propertyType == SerializedPropertyType.LayerMask || property.propertyType == SerializedPropertyType.ObjectReference);

        internal void ImportTsvFile(string filePath = null)
        {
            filePath = filePath ?? EditorUtility.OpenFilePanel("Import TSV from Google Sheets", "", "tsv");
            if (string.IsNullOrEmpty(filePath)) return;
            try { ImportTsv(File.ReadAllText(filePath)); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            { ClipboardMessage("TSV import failed: " + error.Message, LogType.Error); }
        }

        internal void ImportTsv(string text)
        {
            try
            {
                var data = ParseCells((text ?? "").TrimStart('\ufeff'));
                var headers = data[0].Select(header => header.Trim()).ToArray();
                if (headers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != headers.Length)
                    throw new FormatException("TSV contains duplicate column headers.");
                var guidIndex = Array.FindIndex(headers, header => string.Equals(header, "GUID", StringComparison.OrdinalIgnoreCase));
                var localIndex = Array.FindIndex(headers, header => string.Equals(header, "Local ID", StringComparison.OrdinalIgnoreCase));
                if (guidIndex < 0) throw new FormatException("TSV requires a GUID column and a header row. Copy the headers from the exported table.");
                var columns = new Dictionary<int, ComponentTableCell>();
                for (var index = 0; index < headers.Length; index++)
                {
                    if (index == guidIndex || index == localIndex || string.Equals(headers[index], "Asset", StringComparison.OrdinalIgnoreCase)) continue;
                    var matches = _columnFields.Values.Where(column => string.Equals(TsvColumnTitle(column), headers[index], StringComparison.OrdinalIgnoreCase)
                        || string.Equals(column.ColumnKey, headers[index], StringComparison.Ordinal)).ToArray();
                    if (matches.Length != 1) throw new FormatException("Unknown or ambiguous TSV column: " + headers[index]);
                    columns[index] = matches[0];
                }
                if (columns.Values.Select(column => column.ColumnKey).Distinct().Count() != columns.Count)
                    throw new FormatException("The same field is included more than once in TSV.");
                var targets = _assets.Where(asset => asset != null).GroupBy(AssetGuid)
                    .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);
                var cells = new List<ComponentTableCell>(); var values = new List<object>(); var types = new List<string>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var seenTargets = new HashSet<Object>();
                var matched = 0; var skipped = 0; var ignored = 0;
                for (var row = 1; row < data.Count; row++)
                {
                    if (data[row].All(string.IsNullOrWhiteSpace)) continue;
                    var guid = data[row][guidIndex].Trim();
                    if (guid.Length != 32 || !guid.All(Uri.IsHexDigit)) throw new FormatException($"Row {row + 1}: invalid asset GUID.");
                    var identity = guid + (localIndex >= 0 ? ":" + data[row][localIndex].Trim() : "");
                    if (!seen.Add(identity)) throw new FormatException($"Row {row + 1}: this asset occurs more than once in TSV.");
                    if (!targets.TryGetValue(guid, out var candidates)) { skipped++; continue; }
                    if (localIndex >= 0)
                    {
                        var localText = data[row][localIndex].Trim();
                        if (localText.StartsWith("id:", StringComparison.OrdinalIgnoreCase)) localText = localText.Substring(3);
                        if (!long.TryParse(localText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var localId))
                            throw new FormatException($"Row {row + 1}: invalid Local ID.");
                        candidates = candidates.Where(asset => AssetLocalId(asset) == localId).ToArray();
                    }
                    if (candidates.Length == 0) { skipped++; continue; }
                    if (candidates.Length != 1) throw new FormatException($"Row {row + 1}: GUID matches multiple subassets. Include the exported Local ID column.");
                    if (!seenTargets.Add(candidates[0])) throw new FormatException($"Row {row + 1}: this asset occurs more than once in TSV.");
                    matched++;
                    using (var serialized = new SerializedObject(candidates[0]))
                    foreach (var column in columns)
                    {
                        var cell = new ComponentTableCell(candidates[0], column.Value.ComponentType, column.Value.Path);
                        var input = data[row][column.Key];
                        // Find only local fields: never follow shared references during import.
                        var property = ComponentTableCells.Find(serialized, _containerPath, cell);
                        if (!TsvSupported(property)) { ignored++; continue; }
                        if (input == TsvPropertyText(property, cell)) continue;
                        object value;
                        try { value = ParseTsvValue(property, cell, input); }
                        catch (Exception error) when (error is FormatException || error is OverflowException || error is ArgumentException)
                        { throw new FormatException($"Row {row + 1}, {headers[column.Key]}: {error.Message}"); }
                        if (Equals(value, property.boxedValue)) continue;
                        cells.Add(cell); values.Add(value); types.Add(ComponentTableCells.Compatibility(cell, property));
                    }
                }
                if (cells.Count > 0)
                {
                    var error = ComponentTableCells.ApplyValues(cells, _containerPath, values, types);
                    if (error != null) throw new InvalidOperationException(error);
                    QueueRefresh(false);
                }
                ClipboardMessage($"Imported TSV: {matched} matched rows, {cells.Count} changed cells, {skipped} rows outside this asset type skipped."
                    + (ignored > 0 ? $" {ignored} shared, missing or unsupported cells ignored." : "")
                    + (cells.Count > 0 ? " Undo is available." : ""));
            }
            catch (Exception error) when (error is FormatException || error is OverflowException || error is InvalidOperationException || error is ArgumentException)
            { ClipboardMessage("TSV import: " + error.Message + " No changes were applied.", LogType.Error); }
        }

        private static object ParseTsvValue(SerializedProperty property, ComponentTableCell cell, string text)
        {
            var current = property.boxedValue;
            switch (property.propertyType)
            {
                case SerializedPropertyType.String: return text;
                case SerializedPropertyType.Boolean:
                    if (bool.TryParse(text.Trim(), out var boolean)) return boolean;
                    if (text.Trim() == "0" || text.Trim() == "1") return text.Trim() == "1";
                    throw new FormatException("Use TRUE/FALSE or 1/0.");
                case SerializedPropertyType.Integer:
                case SerializedPropertyType.LayerMask:
                    var integer = decimal.Parse(SpreadsheetNumber(text), NumberStyles.Float, CultureInfo.InvariantCulture);
                    if (integer != decimal.Truncate(integer)) throw new FormatException("An integer value is required.");
                    if (current is LayerMask) return new LayerMask { value = decimal.ToInt32(integer) };
                    return Convert.ChangeType(integer, current.GetType(), CultureInfo.InvariantCulture);
                case SerializedPropertyType.Float:
                    var number = double.Parse(SpreadsheetNumber(text), NumberStyles.Float, CultureInfo.InvariantCulture);
                    if (double.IsNaN(number) || double.IsInfinity(number)) throw new FormatException("A finite number is required.");
                    var value = Convert.ChangeType(number, current.GetType(), CultureInfo.InvariantCulture);
                    if (value is float single && float.IsInfinity(single)) throw new OverflowException("The number exceeds the field's range.");
                    return value;
                case SerializedPropertyType.Enum:
                    var enumType = ComponentTableCells.FieldType(cell);
                    if (string.IsNullOrWhiteSpace(text) || decimal.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out _)) throw new FormatException("Use enum names, not numbers.");
                    var parsed = Enum.Parse(enumType, text.Trim(), true);
                    return current.GetType().IsEnum ? parsed : Convert.ChangeType(parsed, current.GetType(), CultureInfo.InvariantCulture);
                case SerializedPropertyType.Character:
                    if (text.Length != 1) throw new FormatException("One character is required.");
                    return Convert.ChangeType(text[0], current.GetType(), CultureInfo.InvariantCulture);
                case SerializedPropertyType.ObjectReference: return ParseTsvObject(text, ComponentTableCells.FieldType(cell));
                default: throw new InvalidOperationException("Unsupported TSV field type.");
            }
        }

        private static string SpreadsheetNumber(string text)
        {
            text = text.Trim();
            return text.Contains(",") && !text.Contains(".") ? text.Replace(',', '.') : text;
        }

        private static Object ParseTsvObject(string text, Type type)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var guid = text.Trim();
            if (guid.Length != 32 || !guid.All(Uri.IsHexDigit)) throw new FormatException("An asset GUID is required.");
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) || type == null) throw new FormatException("Reference GUID is missing or does not match the field type.");
            var main = AssetDatabase.LoadMainAssetAtPath(path);
            if (main != null && type.IsInstanceOfType(main)) return main;
            var matches = AssetDatabase.LoadAllAssetsAtPath(path).Where(type.IsInstanceOfType).ToArray();
            if (matches.Length == 1) return matches[0];
            throw new FormatException(matches.Length > 1 ? "Reference GUID matches multiple assets of this field type."
                : "Reference GUID is missing or does not match the field type.");
        }
    }
}
