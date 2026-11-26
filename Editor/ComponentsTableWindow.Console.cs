using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Anvelop.Components.Editor
{
    public sealed partial class ComponentsTableWindow
    {
        [Serializable]
        private sealed class ConsoleEntry
        {
            public string Message;
            public string Timestamp;
            public LogType Type;
        }

        [SerializeField] private List<ConsoleEntry> _consoleEntries = new List<ConsoleEntry>();
        private bool _showConsole;
        private bool _consoleTimestamps = true;
        private bool _consoleShowOnLog;
        private float _consoleHeight = 180;
        private bool _consoleFollowing = true;
        private bool _consoleRefreshQueued;
        private bool _consoleScrollQueued;
        private bool _consoleUpdating;
        private bool _consoleDraggingScrollbar;
        private VisualElement _consolePanel;
        private VisualElement _consoleOutput;
        private ListView _consoleList;
        private ScrollView _consoleScroll;
        private Button _consoleToggle;
        private Button _consoleCopy;
        private Button _consoleClear;
        private Label _consoleCount;
        private Label _consoleEmpty;
        private readonly int[] _consoleLevels = new int[3];
        private readonly Label[] _consoleLevelLabels = new Label[3];
        private readonly Texture[] _consoleIcons = new Texture[3];
        internal static string ConsolePreferenceKey => "Anvelop.Components.Table.Console." + Application.dataPath;
        internal static string ConsoleTimestampsPreferenceKey => ConsolePreferenceKey + ".Timestamps";
        internal static string ConsoleShowOnLogPreferenceKey => ConsolePreferenceKey + ".ShowOnLog";
        internal static string ConsoleHeightPreferenceKey => ConsolePreferenceKey + ".Height";

        /// <summary>Whether this window's console panel is visible.</summary>
        public bool ConsoleVisible => _showConsole;

        /// <summary>Write to this table's console on Unity's main thread, even while hidden.</summary>
        public void Log(string message, LogType type = LogType.Log)
        {
            // Check before growing the source: measuring new rows can raise highValue
            // during the scroller callback which brought the user to the old edge.
            if (_showConsole && !_consoleDraggingScrollbar && _consoleScroll != null && ConsoleAtBottom())
                _consoleFollowing = true;
            _consoleEntries.Add(new ConsoleEntry
            {
                Message = message ?? string.Empty,
                Timestamp = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture),
                Type = type
            });
            _consoleLevels[ConsoleLevel(type)]++;
            UpdateConsoleControls();
            if (_consoleShowOnLog && !_showConsole) ShowConsole();
            else QueueConsoleRefresh();
        }

        /// <summary>Show or hide the panel without clearing its messages.</summary>
        public void ShowConsole(bool visible = true)
        {
            _showConsole = visible;
            EditorPrefs.SetBool(ConsolePreferenceKey, visible);
            _consolePanel?.EnableInClassList("acmp-hidden", !visible);
            UpdateConsoleControls();
            if (visible) QueueConsoleRefresh();
        }

        /// <summary>Clear this window's messages and resume following new output.</summary>
        public void ClearConsole()
        {
            _consoleEntries.Clear();
            Array.Clear(_consoleLevels, 0, _consoleLevels.Length);
            _consoleFollowing = true;
            _consoleList?.ClearSelection();
            _consoleList?.RefreshItems();
            if (_consoleList != null) _consoleList.style.height = StyleKeyword.Null;
            UpdateConsoleControls();
        }

        private void ReleaseConsoleViews()
        {
            _consolePanel = null; _consoleOutput = null; _consoleList = null; _consoleScroll = null;
            _consoleToggle = null; _consoleCopy = null; _consoleClear = null;
            _consoleCount = null; _consoleEmpty = null;
            Array.Clear(_consoleLevelLabels, 0, _consoleLevelLabels.Length);
            _consoleRefreshQueued = false; _consoleScrollQueued = false;
        }

        private void ConfigureConsole(VisualElement root, VisualElement statusBar)
        {
            _consoleRefreshQueued = false;
            _consoleScrollQueued = false;
            _consoleUpdating = false;
            _consoleDraggingScrollbar = false;
            _consolePanel = new VisualElement { name = "tableConsole" };
            _consolePanel.AddToClassList("acmp-table-console");
            _consolePanel.style.height = _consoleHeight;
            _consolePanel.EnableInClassList("acmp-hidden", !_showConsole);
            _consolePanel.EnableInClassList("acmp-console-no-timestamps", !_consoleTimestamps);

            var resize = new VisualElement { name = "tableConsoleResize", tooltip = "Drag to resize the console" };
            resize.AddToClassList("acmp-console-resize");
            var grip = new VisualElement { pickingMode = PickingMode.Ignore };
            grip.AddToClassList("acmp-console-resize-grip");
            resize.Add(grip);
            resize.AddManipulator(new ConsoleResizeManipulator(this));
            _consolePanel.Add(resize);

            Array.Clear(_consoleLevels, 0, _consoleLevels.Length);
            foreach (var entry in _consoleEntries) _consoleLevels[ConsoleLevel(entry.Type)]++;
            var iconNames = new[] { "console.infoicon.sml", "console.warnicon.sml", "console.erroricon.sml" };
            for (var level = 0; level < _consoleIcons.Length; level++)
                _consoleIcons[level] = EditorGUIUtility.IconContent(iconNames[level]).image;

            var toolbar = new Toolbar { name = "tableConsoleToolbar" };
            toolbar.AddToClassList("acmp-console-toolbar");
            _consoleClear = new ToolbarButton(ClearConsole) { text = "Clear", name = "tableConsoleClear" };
            _consoleClear.AddToClassList("acmp-button");
            toolbar.Add(_consoleClear);
            _consoleCopy = new ToolbarButton(() => CopyConsoleMessage(_consoleList.selectedItem as ConsoleEntry)) { text = "Copy" };
            _consoleCopy.AddToClassList("acmp-button");
            _consoleCopy.name = "tableConsoleCopy";
            _consoleCopy.tooltip = "Copy the complete selected message, including all lines.";
            toolbar.Add(_consoleCopy);
            _consoleCount = new Label();
            _consoleCount.AddToClassList("acmp-console-count");
            toolbar.Add(_consoleCount);
            var counters = new VisualElement { name = "tableConsoleLevels" };
            counters.AddToClassList("acmp-console-levels");
            var levelNames = new[] { "Messages", "Warnings", "Errors" };
            for (var level = 0; level < _consoleLevels.Length; level++)
            {
                var counter = new VisualElement { tooltip = levelNames[level] };
                counter.AddToClassList("acmp-console-level");
                var icon = new Image { image = _consoleIcons[level], pickingMode = PickingMode.Ignore };
                icon.AddToClassList("acmp-console-level-icon");
                icon.EnableInClassList("acmp-console-info-icon", level == 0);
                counter.Add(icon);
                _consoleLevelLabels[level] = new Label { name = "tableConsoleLevelCount" + level };
                counter.Add(_consoleLevelLabels[level]);
                counters.Add(counter);
            }
            toolbar.Add(counters);
            var settings = new ToolbarMenu { text = "Settings", name = "tableConsoleSettings" };
            settings.AddToClassList("acmp-button");
            settings.menu.AppendAction("Show timestamps", _ => SetConsoleTimestamps(!_consoleTimestamps),
                _ => _consoleTimestamps ? DropdownMenuAction.Status.Normal | DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
            settings.menu.AppendAction("Show console on log", _ => SetConsoleShowOnLog(!_consoleShowOnLog),
                _ => _consoleShowOnLog ? DropdownMenuAction.Status.Normal | DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
            toolbar.Add(settings);
            var hide = new ToolbarButton(() => ShowConsole(false)) { text = "×" };
            hide.AddToClassList("acmp-button");
            hide.AddToClassList("acmp-console-close");
            hide.name = "tableConsoleHide";
            hide.tooltip = "Hide the console and keep its messages.";
            toolbar.Add(hide);
            _consolePanel.Add(toolbar);

            _consoleOutput = new VisualElement { name = "tableConsoleOutput" };
            _consoleOutput.AddToClassList("acmp-console-output");
            _consolePanel.Add(_consoleOutput);

            _consoleList = new ListView
            {
                name = "tableConsoleMessages", itemsSource = _consoleEntries,
                virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight,
                selectionType = SelectionType.Single, fixedItemHeight = 24,
                showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly,
                makeItem = MakeConsoleRow, bindItem = BindConsoleRow
            };
            _consoleList.AddToClassList("acmp-console-messages");
            _consoleList.selectionChanged += _ => UpdateConsoleControls();
            _consoleOutput.Add(_consoleList);
            _consoleEmpty = new Label("No messages yet") { name = "tableConsoleEmpty", pickingMode = PickingMode.Ignore };
            _consoleEmpty.AddToClassList("acmp-console-empty");
            _consoleOutput.Add(_consoleEmpty);
            _consoleScroll = _consoleList.Q<ScrollView>();
            _consoleScroll.verticalScroller.valueChanged += value =>
            {
                if (_consoleUpdating || _consoleRefreshQueued) return;
                var atBottom = value >= _consoleScroll.verticalScroller.highValue - 2;
                // Dynamic-height layout changes the scroller as rows are measured.
                // Only user input should suspend following; reaching the edge resumes it.
                if (_consoleDraggingScrollbar || atBottom) _consoleFollowing = atBottom;
            };
            _consoleScroll.RegisterCallback<WheelEvent>(evt =>
            {
                if (evt.delta.y < 0 && _consoleScroll.verticalScroller.highValue > 0) _consoleFollowing = false;
            }, TrickleDown.TrickleDown);
            _consoleScroll.verticalScroller.RegisterCallback<PointerDownEvent>(_ =>
            {
                _consoleDraggingScrollbar = true;
                _consoleFollowing = false;
            }, TrickleDown.TrickleDown);
            _consoleScroll.verticalScroller.RegisterCallback<PointerUpEvent>(_ =>
            {
                _consoleDraggingScrollbar = false;
                _consoleFollowing = ConsoleAtBottom();
            }, TrickleDown.TrickleDown);
            _consoleScroll.verticalScroller.RegisterCallback<PointerCaptureOutEvent>(_ => _consoleDraggingScrollbar = false);
            _consoleScroll.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.UpArrow || evt.keyCode == KeyCode.DownArrow
                    || evt.keyCode == KeyCode.Home || evt.keyCode == KeyCode.End
                    || evt.keyCode == KeyCode.PageUp || evt.keyCode == KeyCode.PageDown) _consoleFollowing = false;
            }, TrickleDown.TrickleDown);
            _consoleScroll.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => { AlignConsoleOutput(); QueueConsoleScroll(); });
            _consoleScroll.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => QueueConsoleScroll());
            _consoleOutput.RegisterCallback<GeometryChangedEvent>(_ => AlignConsoleOutput());
            _consolePanel.RegisterCallback<KeyDownEvent>(ConsoleKeyDown, TrickleDown.TrickleDown);
            root.Add(_consolePanel);

            _consoleToggle = ComponentsEditorUI.Button("Console", () => ShowConsole(!_showConsole));
            _consoleToggle.name = "tableConsoleToggle";
            _consoleToggle.AddToClassList("acmp-console-toggle");
            statusBar.Insert(0, _consoleToggle);
            UpdateConsoleControls();
            if (_showConsole) QueueConsoleRefresh();
        }

        private VisualElement MakeConsoleRow()
        {
            var item = new VisualElement();
            item.AddToClassList("acmp-console-item");
            var row = new VisualElement();
            row.AddToClassList("acmp-console-row");
            item.Add(row);
            var icon = new Image { name = "consoleIcon", pickingMode = PickingMode.Ignore };
            icon.AddToClassList("acmp-console-icon");
            row.Add(icon);
            var time = new Label { name = "consoleTimestamp", enableRichText = false };
            time.AddToClassList("acmp-console-time");
            row.Add(time);
            var message = new Label { name = "consoleMessage", enableRichText = false, focusable = true };
            message.selection.isSelectable = true;
            message.AddToClassList("acmp-console-message");
            row.Add(message);
            row.AddManipulator(new ContextualMenuManipulator(evt =>
            {
                if (!(row.userData is ConsoleEntry entry)) return;
                evt.menu.AppendAction("Copy message", _ => CopyConsoleMessage(entry));
                evt.menu.AppendAction("Copy selected text", _ => EditorGUIUtility.systemCopyBuffer = ConsoleSelectedText(message),
                    _ => ConsoleSelectedText(message).Length > 0 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            }));
            return item;
        }

        private void BindConsoleRow(VisualElement item, int index)
        {
            var row = item.Q(className: "acmp-console-row");
            var entry = _consoleEntries[index];
            var message = row.Q<Label>("consoleMessage");
            if (!ReferenceEquals(row.userData, entry))
            {
                message.selection.cursorIndex = 0;
                message.selection.selectIndex = 0;
            }
            row.userData = entry;
            var icon = row.Q<Image>("consoleIcon");
            icon.image = _consoleIcons[ConsoleLevel(entry.Type)];
            icon.tooltip = entry.Type.ToString();
            icon.EnableInClassList("acmp-console-info-icon", ConsoleLevel(entry.Type) == 0);
            row.Q<Label>("consoleTimestamp").text = entry.Timestamp;
            message.text = entry.Message;
            row.EnableInClassList("acmp-console-warning", entry.Type == LogType.Warning);
            row.EnableInClassList("acmp-console-error", entry.Type == LogType.Error || entry.Type == LogType.Exception || entry.Type == LogType.Assert);
        }

        private static string ConsoleSelectedText(TextElement message)
        {
            var start = Mathf.Clamp(Mathf.Min(message.selection.cursorIndex, message.selection.selectIndex), 0, message.text.Length);
            var end = Mathf.Clamp(Mathf.Max(message.selection.cursorIndex, message.selection.selectIndex), start, message.text.Length);
            return message.text.Substring(start, end - start);
        }

        private static void CopyConsoleMessage(ConsoleEntry entry)
        {
            if (entry != null) EditorGUIUtility.systemCopyBuffer = entry.Message;
        }

        private void ConsoleKeyDown(KeyDownEvent evt)
        {
            if (!(evt.ctrlKey || evt.commandKey) || evt.keyCode != KeyCode.C) return;
            if (evt.target is TextElement text && ConsoleSelectedText(text).Length > 0)
                EditorGUIUtility.systemCopyBuffer = ConsoleSelectedText(text);
            else CopyConsoleMessage(_consoleList.selectedItem as ConsoleEntry);
            evt.StopPropagation(); evt.PreventDefault();
        }

        private void SetConsoleTimestamps(bool visible)
        {
            _consoleTimestamps = visible;
            EditorPrefs.SetBool(ConsoleTimestampsPreferenceKey, visible);
            _consolePanel.EnableInClassList("acmp-console-no-timestamps", !visible);
        }

        private bool ConsoleAtBottom() => _consoleScroll.verticalScroller.value >= _consoleScroll.verticalScroller.highValue - 2;

        private static int ConsoleLevel(LogType type) => type == LogType.Warning ? 1
            : type == LogType.Error || type == LogType.Exception || type == LogType.Assert ? 2 : 0;

        private void SetConsoleShowOnLog(bool enabled)
        {
            _consoleShowOnLog = enabled;
            EditorPrefs.SetBool(ConsoleShowOnLogPreferenceKey, enabled);
        }

        private void AlignConsoleOutput()
        {
            if (_consoleEntries.Count == 0 || _consoleOutput == null) return;
            var available = _consoleOutput.contentRect.height;
            var content = _consoleScroll.contentContainer.resolvedStyle.height;
            if (!(available > 0)) return;
            var height = content > 0 ? Mathf.Min(content, available) : available;
            // Constrain the list itself, leaving virtualization's content padding intact.
            // The enclosing panel aligns a short history to its bottom edge.
            if (Mathf.Abs(_consoleList.resolvedStyle.height - height) > 0.5f) _consoleList.style.height = height;
        }

        private void UpdateConsoleControls()
        {
            if (_consoleToggle != null)
            {
                _consoleToggle.text = _consoleEntries.Count == 0 ? "Console" : $"Console ({_consoleEntries.Count})";
                _consoleToggle.EnableInClassList("acmp-console-toggle-active", _showConsole);
                _consoleToggle.tooltip = _showConsole ? "Hide table console" : "Show table console";
            }
            if (_consoleCount != null) _consoleCount.tooltip = $"{_consoleEntries.Count} messages in this table console";
            for (var level = 0; level < _consoleLevelLabels.Length; level++)
                if (_consoleLevelLabels[level] != null) _consoleLevelLabels[level].text = _consoleLevels[level].ToString(CultureInfo.InvariantCulture);
            _consoleClear?.SetEnabled(_consoleEntries.Count > 0);
            _consoleCopy?.SetEnabled(_consoleList?.selectedItem is ConsoleEntry);
            _consoleEmpty?.EnableInClassList("acmp-hidden", _consoleEntries.Count > 0);
            _consoleList?.EnableInClassList("acmp-hidden", _consoleEntries.Count == 0);
        }

        private void QueueConsoleRefresh()
        {
            if (!_showConsole || _consolePanel == null || _consoleRefreshQueued) return;
            _consoleRefreshQueued = true;
            var list = _consoleList;
            _consolePanel.schedule.Execute(() =>
            {
                if (list != _consoleList) return;
                _consoleUpdating = true;
                list.RefreshItems();
                _consoleUpdating = false;
                _consoleRefreshQueued = false;
                AlignConsoleOutput();
                QueueConsoleScroll();
            });
        }

        private sealed class ConsoleResizeManipulator : PointerManipulator
        {
            private readonly ComponentsTableWindow _window;
            private int _pointer = -1;
            private float _startY;
            private float _startHeight;

            internal ConsoleResizeManipulator(ComponentsTableWindow window) => _window = window;
            protected override void RegisterCallbacksOnTarget()
            {
                target.RegisterCallback<PointerDownEvent>(Down);
                target.RegisterCallback<PointerMoveEvent>(Move);
                target.RegisterCallback<PointerUpEvent>(Up);
                target.RegisterCallback<PointerCaptureOutEvent>(CaptureOut);
            }
            protected override void UnregisterCallbacksFromTarget()
            {
                target.UnregisterCallback<PointerDownEvent>(Down);
                target.UnregisterCallback<PointerMoveEvent>(Move);
                target.UnregisterCallback<PointerUpEvent>(Up);
                target.UnregisterCallback<PointerCaptureOutEvent>(CaptureOut);
            }
            private void Down(PointerDownEvent evt)
            {
                if (evt.button != 0 || _pointer >= 0) return;
                _pointer = evt.pointerId;
                _startY = evt.position.y;
                _startHeight = _window._consolePanel.resolvedStyle.height;
                target.CapturePointer(_pointer);
                target.AddToClassList("acmp-console-resizing");
                evt.StopPropagation();
            }
            private void Move(PointerMoveEvent evt)
            {
                if (evt.pointerId != _pointer) return;
                _window._consoleHeight = Mathf.Clamp(_startHeight + _startY - evt.position.y, 90,
                    Mathf.Max(90, _window.rootVisualElement.resolvedStyle.height * 0.65f));
                _window._consolePanel.style.height = _window._consoleHeight;
                evt.StopPropagation();
            }
            private void Up(PointerUpEvent evt)
            {
                if (evt.pointerId != _pointer || evt.button != 0) return;
                target.ReleasePointer(_pointer);
                Finish();
                evt.StopPropagation();
            }
            private void CaptureOut(PointerCaptureOutEvent evt) { if (evt.pointerId == _pointer) Finish(); }
            private void Finish()
            {
                _pointer = -1;
                target.RemoveFromClassList("acmp-console-resizing");
                EditorPrefs.SetFloat(ConsoleHeightPreferenceKey, _window._consoleHeight);
            }
        }

        private void QueueConsoleScroll()
        {
            if (!_showConsole || !_consoleFollowing || _consoleScrollQueued || _consoleEntries.Count == 0) return;
            _consoleScrollQueued = true;
            var list = _consoleList;
            _consolePanel.schedule.Execute(() =>
            {
                if (list != _consoleList) return;
                _consoleScrollQueued = false;
                if (!_showConsole || !_consoleFollowing || _consoleEntries.Count == 0) return;
                _consoleUpdating = true;
                list.ScrollToItem(-1);
                _consoleUpdating = false;
            });
        }
    }
}
