using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        [SerializeField] private string _sortColumn = "asset";
        [SerializeField] private bool _sortDescending;
        private readonly List<Object> _rowOrder = new List<Object>();
        private Type _rowOrderType;
        private string _rowOrderContainer;
        private bool _sortRowsRequested = true;

        private readonly struct SortValue
        {
            internal readonly bool Missing;
            internal readonly object Value;
            internal SortValue(bool missing, object value) { Missing = missing; Value = value; }
        }

        private void ChangeSort(string key)
        {
            _sortDescending = _sortColumn == key && !_sortDescending;
            _sortColumn = key;
            _sortRowsRequested = true;
            ApplyFilter();
            _table.Focus();
        }

        private void UpdateRowOrder()
        {
            if (_rowOrderType != AssetType || _rowOrderContainer != _containerPath)
            {
                _rowOrder.Clear(); _sortRowsRequested = true;
                _rowOrderType = AssetType; _rowOrderContainer = _containerPath;
            }
            var assets = new HashSet<Object>(_assets);
            _rowOrder.RemoveAll(asset => asset == null || !assets.Contains(asset));
            var existing = new HashSet<Object>(_rowOrder);
            _rowOrder.AddRange(_assets.Where(asset => !existing.Contains(asset)));
            if (_sortColumn != "asset" && !_columnFields.ContainsKey(_sortColumn)) _sortRowsRequested = true;
            if (!_sortRowsRequested) return;
            SortRows(_rowOrder); _sortRowsRequested = false;
        }

        private void SortRows(List<Object> rows)
        {
            if (_sortColumn != "asset" && !_columnFields.ContainsKey(_sortColumn))
            { _sortColumn = "asset"; _sortDescending = false; }
            var field = _sortColumn == "asset" ? null : _columnFields[_sortColumn];
            var keys = rows.Select((owner, index) => new
            {
                Owner = owner, Index = index, Name = owner.name, Path = AssetDatabase.GetAssetPath(owner),
                Value = field == null ? new SortValue(false, owner.name) : ReadSortValue(owner, field)
            }).ToArray();
            Array.Sort(keys, (a, b) =>
            {
                var order = a.Value.Missing.CompareTo(b.Value.Missing);
                if (order != 0) return order;
                order = _sortDescending ? CompareSortValues(b.Value.Value, a.Value.Value)
                    : CompareSortValues(a.Value.Value, b.Value.Value);
                if (order != 0) return order;
                order = CompareNaturalText(a.Name, b.Name);
                if (order != 0) return order;
                order = StringComparer.Ordinal.Compare(a.Path, b.Path);
                return order != 0 ? order : a.Index.CompareTo(b.Index);
            });
            rows.Clear(); rows.AddRange(keys.Select(key => key.Owner));
        }

        private SortValue ReadSortValue(Object owner, ComponentTableCell field)
        {
            if (string.IsNullOrEmpty(field.Path))
                return new SortValue(ComponentsContainer.Resolve(SimpleComponent(owner, field.ComponentType)) == null, "Present");
            return ComponentTableCells.Read(new ComponentTableCell(owner, field.ComponentType, field.Path), _containerPath, property =>
            {
                if (property == null) return new SortValue(true, null);
                if (property.isArray && property.propertyType != SerializedPropertyType.String)
                    return new SortValue(false, property.arraySize);
                if (property.propertyType == SerializedPropertyType.ObjectReference)
                    return new SortValue(false, property.objectReferenceValue != null ? property.objectReferenceValue.name : "");
                try { return new SortValue(false, SortComparableValue(property.boxedValue)); }
                catch (Exception error) when (error is InvalidOperationException || error is NotSupportedException || error is ArgumentException)
                { return new SortValue(false, property.type); }
            });
        }

        private static object SortComparableValue(object value)
        {
            switch (value)
            {
                case Vector2 v2: return new double[] { v2.x, v2.y };
                case Vector3 v3: return new double[] { v3.x, v3.y, v3.z };
                case Vector4 v4: return new double[] { v4.x, v4.y, v4.z, v4.w };
                case Vector2Int v2i: return new double[] { v2i.x, v2i.y };
                case Vector3Int v3i: return new double[] { v3i.x, v3i.y, v3i.z };
                case Quaternion rotation: return new double[] { rotation.x, rotation.y, rotation.z, rotation.w };
                case Color color: return new double[] { color.r, color.g, color.b, color.a };
                case LayerMask mask: return mask.value;
                default: return value ?? "";
            }
        }

        private static int CompareSortValues(object a, object b)
        {
            if (a is string aText && b is string bText) return CompareNaturalText(aText, bText);
            if (a is double[] aParts && b is double[] bParts)
            {
                for (var i = 0; i < Math.Min(aParts.Length, bParts.Length); i++)
                { var order = aParts[i].CompareTo(bParts[i]); if (order != 0) return order; }
                return aParts.Length.CompareTo(bParts.Length);
            }
            if (a != null && b != null && a.GetType() == b.GetType() && a is IComparable comparable)
                return comparable.CompareTo(b);
            return CompareNaturalText(Convert.ToString(a, CultureInfo.InvariantCulture),
                Convert.ToString(b, CultureInfo.InvariantCulture));
        }

        internal static int CompareNaturalText(string a, string b)
        {
            a = a ?? ""; b = b ?? "";
            var left = 0; var right = 0; var zeroOrder = 0;
            while (left < a.Length && right < b.Length)
            {
                if (IsDigit(a[left]) && IsDigit(b[right]))
                {
                    var leftEnd = left; var rightEnd = right;
                    while (leftEnd < a.Length && IsDigit(a[leftEnd])) leftEnd++;
                    while (rightEnd < b.Length && IsDigit(b[rightEnd])) rightEnd++;
                    var leftStart = left; var rightStart = right;
                    while (leftStart < leftEnd && a[leftStart] == '0') leftStart++;
                    while (rightStart < rightEnd && b[rightStart] == '0') rightStart++;
                    var order = (leftEnd - leftStart).CompareTo(rightEnd - rightStart);
                    if (order != 0) return order;
                    for (var i = 0; i < leftEnd - leftStart; i++)
                    {
                        order = a[leftStart + i].CompareTo(b[rightStart + i]);
                        if (order != 0) return order;
                    }
                    if (zeroOrder == 0) zeroOrder = (leftEnd - left).CompareTo(rightEnd - right);
                    left = leftEnd; right = rightEnd;
                }
                else
                {
                    var order = string.Compare(a, left, b, right, 1, StringComparison.OrdinalIgnoreCase);
                    if (order != 0) return order;
                    left++; right++;
                }
            }
            var remainder = (a.Length - left).CompareTo(b.Length - right);
            return remainder != 0 ? remainder : zeroOrder;
        }

        private static bool IsDigit(char value) => value >= '0' && value <= '9';

        private void UpdateSortButton(Button button, string key, string title)
        {
            var active = _sortColumn == key;
            button.text = active ? (_sortDescending ? "↓" : "↑") : "↕";
            button.EnableInClassList("acmp-column-sorted", active);
            button.tooltip = active
                ? $"Last sort: {title} {(_sortDescending ? "descending" : "ascending")}. Click to reverse; Refresh reapplies this sort."
                : "Sort by " + title + " ascending";
        }

        private void UpdateSortButtons()
        {
            foreach (var button in rootVisualElement.Query<Button>(className: "acmp-column-sort").ToList())
            {
                var key = button.userData as string;
                var title = _table.columns.FirstOrDefault(column => column.name == key)?.title ?? "Asset";
                UpdateSortButton(button, key, title);
            }
        }
    }
}
