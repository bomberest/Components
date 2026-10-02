using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        private ToolbarSearchField _search;
        private VisualElement _completion;
        private readonly List<Label> _completionRows = new List<Label>();
        private readonly List<string> _completionItems = new List<string>();
        private int _completionIndex = -1;
        private int _completionStart;
        private int _completionEnd;
        private int _completionCaret;
        private bool _completionFocused;
        // The key that just acted on the popup: its release must not refresh either.
        private KeyCode _completionHandledKey = KeyCode.None;
        // The list stays closed for this text after Escape or an accepted suggestion.
        private string _completionClosed;
        // True while a click on a suggestion still has to give focus back to the field.
        private bool _completionRefocus;
        private IVisualElementScheduledItem _completionFocusRestore;

        private bool CompletionOpen => _completion != null && !_completion.ClassListContains("acmp-hidden");

        private void ConfigureFilterCompletion(ToolbarSearchField search)
        {
            _completionFocusRestore?.Pause();
            _search = search;
            _completionFocused = false;
            _completion = new VisualElement
            { name = "filterCompletion", pickingMode = PickingMode.Position, focusable = false };
            _completion.AddToClassList("acmp-filter-popup");
            _completion.EnableInClassList("acmp-hidden", true);
            rootVisualElement.Add(_completion);
            // Unity blurs the focused element when the pointer goes down on something
            // that cannot take focus, and a suggestion row cannot. The release that
            // follows the click is the first reliable moment to take focus back.
            rootVisualElement.UnregisterCallback<PointerUpEvent>(CompletionPointerUp);
            rootVisualElement.RegisterCallback<PointerUpEvent>(CompletionPointerUp);
            // Runs before the row handler of the same click, so a pending restore can
            // never survive into a later, unrelated click.
            rootVisualElement.UnregisterCallback<PointerDownEvent>(CompletionPointerDown, TrickleDown.TrickleDown);
            rootVisualElement.RegisterCallback<PointerDownEvent>(CompletionPointerDown, TrickleDown.TrickleDown);
            var cancel = search.Q<Button>(className: "unity-search-field-base__cancel-button");
            cancel?.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0) return;
                _completionRefocus = false; _completionFocusRestore?.Pause();
                search.value = ""; DismissCompletion();
                var focused = search.panel?.focusController?.focusedElement as VisualElement;
                if (focused != null && (focused == search || search.Contains(focused))) focused.Blur();
                evt.StopImmediatePropagation(); evt.PreventDefault();
            }, TrickleDown.TrickleDown);
            cancel?.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.button != 0) return;
                evt.StopImmediatePropagation(); evt.PreventDefault();
            }, TrickleDown.TrickleDown);
            search.RegisterCallback<KeyDownEvent>(CompletionKeyDown, TrickleDown.TrickleDown);
            search.RegisterCallback<KeyUpEvent>(CompletionKeyUp, TrickleDown.TrickleDown);
            search.RegisterCallback<PointerDownEvent>(_ => _completionClosed = null, TrickleDown.TrickleDown);
            search.RegisterCallback<PointerUpEvent>(_ => RefreshCompletion(), TrickleDown.TrickleDown);
            search.RegisterCallback<FocusInEvent>(_ => { _completionFocused = true; RefreshCompletion(); });
            search.RegisterCallback<FocusOutEvent>(_ => { _completionFocused = false; HideCompletion(); });
            search.RegisterCallback<GeometryChangedEvent>(_ => PositionCompletion());
        }

        private void CompletionPointerDown(PointerDownEvent evt)
        {
            _completionRefocus = false; _completionFocusRestore?.Pause();
        }

        private void CompletionPointerUp(PointerUpEvent evt)
        {
            if (!_completionRefocus) return;
            _completionRefocus = false;
            FocusSearch();
            SetCaret(_completionCaret);
        }

        /// <summary>Puts focus back into the search box so typing can continue.</summary>
        private void FocusSearch()
        {
            if (_search == null) return;
            var input = _search.Q("unity-text-input") ?? _search.Q<TextElement>();
            (input ?? (VisualElement)_search).Focus();
        }

        /// <summary>Recomputes the suggestions for the caret and shows or hides the popup.</summary>
        private void RefreshCompletion()
        {
            if (_completion == null || _search == null) return;
            var text = _search.value ?? string.Empty;
            if (!_completionFocused || _completionClosed == text)
            {
                HideCompletion();
                return;
            }
            var suggestion = ComponentTableFilterCompletion.Suggest(text, CaretIndex(), _columnFields.Values);
            _completionStart = suggestion.Start;
            _completionEnd = suggestion.End;
            ShowCompletion(suggestion.Items);
        }

        /// <summary>Closes the list for the current query, as Escape does.</summary>
        internal void DismissCompletion()
        {
            if (_completion == null) return;
            _completionClosed = _search?.value ?? string.Empty;
            _completionHandledKey = KeyCode.Escape;
            HideCompletion();
        }

        private void ShowCompletion(List<string> items)
        {
            if (items == null || items.Count == 0)
            {
                HideCompletion();
                return;
            }
            // Rebuilding resets the highlight, so unchanged suggestions keep the row
            // the user selected. Key events after a move must not undo it.
            if (CompletionOpen && SameItems(items, _completionItems))
            {
                PositionCompletion();
                return;
            }
            _completionItems.Clear();
            _completionRows.Clear();
            _completion.Clear();
            _completionItems.AddRange(items);
            for (var index = 0; index < items.Count; index++)
            {
                var row = new Label(items[index]) { focusable = false };
                row.AddToClassList("acmp-filter-option");
                row.tooltip = ComponentTableFilterCompletion.Describe(items[index], _columnFields.Values) + "\nEnter, Tab or click to complete";
                var captured = index;
                row.RegisterCallback<PointerDownEvent>(evt =>
                {
                    _completionIndex = captured;
                    ApplyCompletion();
                    // The click blurs the field; take focus back on the pointer release.
                    _completionRefocus = true;
                    evt.StopPropagation(); evt.PreventDefault();
                });
                _completionRows.Add(row);
                _completion.Add(row);
            }
            _completionIndex = 0;
            HighlightCompletion();
            _completion.EnableInClassList("acmp-hidden", false);
            _completion.BringToFront();
            PositionCompletion();
        }

        private void HideCompletion()
        {
            if (_completion == null) return;
            _completion.EnableInClassList("acmp-hidden", true);
            _completion.Clear();
            _completionItems.Clear();
            _completionRows.Clear();
            _completionIndex = -1;
        }

        private void HighlightCompletion()
        {
            for (var index = 0; index < _completionRows.Count; index++)
                _completionRows[index].EnableInClassList("acmp-filter-option-selected", index == _completionIndex);
        }

        private void MoveCompletion(int delta)
        {
            if (_completionItems.Count == 0) return;
            if (_completionIndex < 0) _completionIndex = delta > 0 ? 0 : _completionItems.Count - 1;
            else _completionIndex = (_completionIndex + delta + _completionItems.Count) % _completionItems.Count;
            HighlightCompletion();
        }

        private void CompletionKeyDown(KeyDownEvent evt)
        {
            if (!CompletionOpen) return;
            switch (evt.keyCode)
            {
                case KeyCode.DownArrow: MoveCompletion(1); break;
                case KeyCode.UpArrow: MoveCompletion(-1); break;
                case KeyCode.Tab when evt.shiftKey: MoveCompletion(-1); break;
                case KeyCode.Tab:
                case KeyCode.Return:
                case KeyCode.KeypadEnter: ApplyCompletion(evt.keyCode); break;
                default: return;
            }
            evt.StopPropagation();
            evt.PreventDefault();
        }

        private void CompletionKeyUp(KeyUpEvent evt)
        {
            // Releasing a key the popup already acted on must not refresh the list:
            // that rebuild would move the highlight back to the first row.
            if (evt.keyCode == _completionHandledKey)
            {
                _completionHandledKey = KeyCode.None;
                evt.StopPropagation();
                evt.PreventDefault();
                return;
            }
            if (CompletionOpen && IsCompletionKey(evt.keyCode))
            {
                evt.StopPropagation();
                evt.PreventDefault();
                return;
            }
            RefreshCompletion();
        }

        private static bool IsCompletionKey(KeyCode key) =>
            key == KeyCode.UpArrow || key == KeyCode.DownArrow || key == KeyCode.Tab
            || key == KeyCode.Return || key == KeyCode.KeypadEnter;

        private static bool SameItems(List<string> left, List<string> right)
        {
            if (left.Count != right.Count) return false;
            for (var index = 0; index < left.Count; index++)
                if (!string.Equals(left[index], right[index], StringComparison.Ordinal)) return false;
            return true;
        }

        private void ApplyCompletion(KeyCode trigger = KeyCode.None)
        {
            if (!CompletionOpen || _completionItems.Count == 0) return;
            var index = Mathf.Clamp(_completionIndex < 0 ? 0 : _completionIndex, 0, _completionItems.Count - 1);
            var item = _completionItems[index];
            var text = _search.value ?? string.Empty;
            var start = Mathf.Clamp(_completionStart, 0, text.Length);
            var end = Mathf.Clamp(_completionEnd, start, text.Length);
            var updated = text.Substring(0, start) + item + text.Substring(end);
            _search.value = updated;
            _completionHandledKey = trigger;
            // The list stays closed for the text just produced; typing opens it again.
            _completionClosed = updated;
            HideCompletion();
            _completionCaret = start + item.Length;
            FocusSearch();
            SetCaret(_completionCaret);
            // Focus and caret are restored once the field has processed the new text and
            // the panel has applied any pending focus change caused by the click.
            _completionFocusRestore?.Pause();
            _completionFocusRestore = _completion.schedule.Execute(() => { FocusSearch(); SetCaret(_completionCaret); });
        }

        private int CaretIndex()
        {
            var length = _search?.value?.Length ?? 0;
            var input = _search?.Q("unity-text-input");
            if (input is ITextSelection selection) return Mathf.Clamp(selection.cursorIndex, 0, length);
            if (input?.Q<TextElement>()?.selection is ITextSelection nested) return Mathf.Clamp(nested.cursorIndex, 0, length);
            return length;
        }

        private void SetCaret(int index)
        {
            var input = _search?.Q("unity-text-input");
            if (input is ITextSelection selection) { selection.selectIndex = index; selection.cursorIndex = index; return; }
            if (input?.Q<TextElement>()?.selection is ITextSelection nested)
            { nested.selectIndex = index; nested.cursorIndex = index; }
        }

        private void PositionCompletion()
        {
            if (_completion == null || _search == null || !CompletionOpen) return;
            var bounds = _search.worldBound;
            var origin = rootVisualElement.WorldToLocal(bounds.position);
            _completion.style.left = origin.x;
            _completion.style.top = origin.y + bounds.height;
            _completion.style.width = Mathf.Max(160, bounds.width);
        }
    }
}
