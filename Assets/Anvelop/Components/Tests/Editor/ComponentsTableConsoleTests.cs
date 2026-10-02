using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Anvelop.Components.Editor;

namespace Anvelop.Components.Tests
{
    public sealed class ComponentsTableConsoleTests
    {
        private ComponentsTableWindow window;
        private string clipboard;
        private (bool Exists, float Value) heightPreference;
        private readonly Dictionary<string, (bool Exists, bool Value)> preferences = new Dictionary<string, (bool, bool)>();
        private ListView Messages => window.rootVisualElement.Q<ListView>("tableConsoleMessages");
        private ScrollView Scroll => Messages.Q<ScrollView>();
        private Label Message(string text) => Messages.Query<Label>("consoleMessage").ToList().FirstOrDefault(label => label.text == text);

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires graphics.");
            clipboard = EditorGUIUtility.systemCopyBuffer;
            foreach (var key in new[] { ComponentsTableWindow.ConsolePreferenceKey, ComponentsTableWindow.ConsoleTimestampsPreferenceKey,
                ComponentsTableWindow.ConsoleShowOnLogPreferenceKey })
                preferences[key] = (EditorPrefs.HasKey(key), EditorPrefs.GetBool(key));
            heightPreference = (EditorPrefs.HasKey(ComponentsTableWindow.ConsoleHeightPreferenceKey), EditorPrefs.GetFloat(ComponentsTableWindow.ConsoleHeightPreferenceKey));
            EditorPrefs.SetBool(ComponentsTableWindow.ConsolePreferenceKey, false);
            EditorPrefs.SetBool(ComponentsTableWindow.ConsoleTimestampsPreferenceKey, true);
            EditorPrefs.SetBool(ComponentsTableWindow.ConsoleShowOnLogPreferenceKey, false);
            EditorPrefs.SetFloat(ComponentsTableWindow.ConsoleHeightPreferenceKey, 180);
            window = ScriptableObject.CreateInstance<ComponentsTableWindow>();
            window.ShowUtility(); window.position = new Rect(80, 80, 900, 600); window.CreateGUI();
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null) window.Close();
            EditorGUIUtility.systemCopyBuffer = clipboard;
            foreach (var item in preferences)
                if (item.Value.Exists) EditorPrefs.SetBool(item.Key, item.Value.Value);
                else EditorPrefs.DeleteKey(item.Key);
            preferences.Clear();
            if (heightPreference.Exists) EditorPrefs.SetFloat(ComponentsTableWindow.ConsoleHeightPreferenceKey, heightPreference.Value);
            else EditorPrefs.DeleteKey(ComponentsTableWindow.ConsoleHeightPreferenceKey);
        }

        [UnityTest]
        public IEnumerator ExtensionOutput_IsWindowScopedHiddenAndLiteral_WithFullAndPartialCopy()
        {
            const string text = "Alpha <b>beta</b>\nSecond line\nКонец";
            var other = ScriptableObject.CreateInstance<ComponentsTableWindow>();
            try
            {
                other.ShowUtility(); other.CreateGUI();
                using (ComponentsTableExtensions.Register("ConsoleTests/Write", context => context.Log(text, LogType.Warning)))
                {
                    Action(window.rootVisualElement.Q<ToolbarMenu>("tableMenu:ConsoleTests"), "Write").Execute();
                    Assert.AreEqual(1, Messages.itemsSource.Count);
                    Assert.AreEqual(0, other.rootVisualElement.Q<ListView>("tableConsoleMessages").itemsSource.Count);
                    Assert.IsFalse(window.ConsoleVisible);
                    window.GetContext().ShowConsole();
                    yield return WaitFor(() => Message(text)?.worldBound.width > 0);
                    var message = Message(text);
                    Assert.IsFalse(message.enableRichText);
                    Assert.IsTrue(message.selection.isSelectable);
                    Assert.IsTrue(message.parent.ClassListContains("acmp-console-warning"));
                    StringAssert.IsMatch(@"^\d{2}:\d{2}:\d{2}\.\d{3}$", message.parent.Q<Label>("consoleTimestamp").text);
                    Messages.SetSelection(new[] { 0 });
                    Click(window.rootVisualElement.Q<Button>("tableConsoleCopy"));
                    Assert.AreEqual(text, EditorGUIUtility.systemCopyBuffer);
                    message.Focus();
                    var wordPosition = (Vector2)message.worldBound.position + new Vector2(12, 6);
                    for (var click = 1; click <= 2; click++)
                    {
                        using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, clickCount = click, mousePosition = wordPosition }))
                            message.SendEvent(down);
                        using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, clickCount = click, mousePosition = wordPosition }))
                            message.SendEvent(up);
                    }
                    Assert.AreEqual(5, Math.Abs(message.selection.cursorIndex - message.selection.selectIndex), "Double-click selects a word in the message.");
                    using (var key = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = KeyCode.C, modifiers = EventModifiers.Control }))
                        message.SendEvent(key);
                    Assert.AreEqual("Alpha", EditorGUIUtility.systemCopyBuffer);
                    var menu = new DropdownMenu();
                    using (var trigger = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 1, mousePosition = message.worldBound.center }))
                    using (var populate = ContextualMenuPopulateEvent.GetPooled(trigger, menu, message, null))
                    {
                        populate.PreventDefault();
                        message.SendEvent(populate);
                    }
                    menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == "Copy message").Execute();
                    Assert.AreEqual(text, EditorGUIUtility.systemCopyBuffer);
                    window.Log("More output");
                    yield return WaitFor(() => Message("More output")?.worldBound.width > 0);
                    Assert.AreEqual(5, Math.Abs(Message(text).selection.cursorIndex - Message(text).selection.selectIndex),
                        "Appending output must preserve selected text in a message that stays visible.");
                }
            }
            finally { other.Close(); }
        }

        [UnityTest]
        public IEnumerator SettingsVisibilityAndHistory_SurviveRebuild_AndClearWorksWhileHidden()
        {
            window.Log("First");
            Action(window.rootVisualElement.Q<ToolbarMenu>("tableMenu:View"), "Console").Execute();
            yield return WaitFor(() => Message("First")?.worldBound.width > 0);
            Assert.AreSame(window.rootVisualElement, window.rootVisualElement.Q("tableConsole").parent);
            var toggle = window.rootVisualElement.Q<Button>("tableConsoleToggle");
            Assert.AreSame(window.rootVisualElement.Q("tableStatusBar"), toggle.parent);
            Assert.AreSame(toggle, toggle.parent.Children().First(), "Console is the leftmost status bar control.");
            Assert.AreEqual(0, toggle.resolvedStyle.borderLeftWidth);
            Assert.LessOrEqual(toggle.worldBound.height, 20);
            var settings = window.rootVisualElement.Q<ToolbarMenu>("tableConsoleSettings");
            Action(settings, "Show timestamps").Execute();
            yield return WaitFor(() => Message("First").parent.Q<Label>("consoleTimestamp").resolvedStyle.display == DisplayStyle.None);
            Assert.IsFalse(EditorPrefs.GetBool(ComponentsTableWindow.ConsoleTimestampsPreferenceKey));
            window.CreateGUI();
            yield return WaitFor(() => Message("First")?.worldBound.width > 0);
            Assert.AreEqual(DisplayStyle.None, Message("First").parent.Q<Label>("consoleTimestamp").resolvedStyle.display);
            Click(window.rootVisualElement.Q<Button>("tableConsoleHide"));
            Assert.IsFalse(window.ConsoleVisible);
            window.Log("Hidden");
            Assert.AreEqual(2, Messages.itemsSource.Count);
            Click(window.rootVisualElement.Q<Button>("tableConsoleToggle"));
            yield return WaitFor(() => Message("Hidden")?.worldBound.width > 0);
            Assert.IsTrue(window.ConsoleVisible);
            Assert.IsTrue(EditorPrefs.GetBool(ComponentsTableWindow.ConsolePreferenceKey));
            Click(window.rootVisualElement.Q<Button>("tableConsoleClear"));
            Assert.AreEqual(0, Messages.itemsSource.Count);
            Assert.IsFalse(window.rootVisualElement.Q<Button>("tableConsoleCopy").enabledSelf);
            window.GetContext().ShowConsole(false);
            window.Log("Clear hidden history");
            window.GetContext().ClearConsole();
            window.ShowConsole();
            yield return null;
            Assert.AreEqual(0, Messages.itemsSource.Count);
        }

        [UnityTest]
        public IEnumerator FollowBottom_ResumesAtEdge_AndDoesNotInterruptReadingOlderMessages()
        {
            for (var index = 0; index < 150; index++) window.Log("Line " + index);
            window.ShowConsole();
            yield return WaitFor(() => Scroll.verticalScroller.highValue > 100 && AtBottom());
            const string first = "New multiline message\nLine two\nLine three";
            window.Log(first);
            yield return WaitFor(() => AtBottom() && Message(first)?.worldBound.width > 0);
            Assert.Less(Messages.Query<Label>("consoleMessage").ToList().Count, 50, "The console must recycle offscreen rows.");
            using (var wheel = WheelEvent.GetPooled(new Event { type = EventType.ScrollWheel, delta = new Vector2(0, -1), mousePosition = Scroll.contentViewport.worldBound.center }))
                Scroll.SendEvent(wheel);
            Scroll.verticalScroller.value = 0;
            yield return WaitFor(() => Message("Line 0")?.worldBound.width > 0);
            yield return null;
            var position = Scroll.verticalScroller.value;
            window.Log("Keep reading older output");
            yield return null; yield return null; yield return null;
            Assert.AreEqual(position, Scroll.verticalScroller.value, 0.1f);
            Scroll.verticalScroller.value = Scroll.verticalScroller.highValue;
            yield return WaitFor(AtBottom);
            window.Log("Resume following");
            yield return WaitFor(() => AtBottom() && Message("Resume following")?.worldBound.width > 0);
            Assert.LessOrEqual(Message("Resume following").worldBound.yMax, Scroll.contentViewport.worldBound.yMax + 1);
        }

        private bool AtBottom() => Scroll.verticalScroller.value >= Scroll.verticalScroller.highValue - 2;

        [UnityTest]
        public IEnumerator SingleLineRows_AreCompactAndAligned_WhileMultilineTextKeepsItsHeight()
        {
            const string text = "Selection sum: 14 (12 numeric cells)";
            window.Log(text);
            window.ShowConsole();
            yield return WaitFor(() => Message(text)?.worldBound.width > 0);
            var message = Message(text);
            var row = message.parent;
            var icon = row.Q<Image>("consoleIcon");
            var time = row.Q<Label>("consoleTimestamp");
            Assert.LessOrEqual(row.worldBound.height, 26, "Single-line output must not reserve space for a large icon.");
            Assert.AreEqual(16, icon.worldBound.width, 0.5f);
            Assert.AreEqual(row.worldBound.center.y, message.worldBound.center.y, 1);
            Assert.AreEqual(message.worldBound.center.y, time.worldBound.center.y, 1);
            Assert.AreEqual(message.worldBound.center.y, icon.worldBound.center.y, 1);
            const string multiline = "First line\nSecond line\nThird line";
            window.Log(multiline);
            yield return WaitFor(() => Message(multiline)?.worldBound.width > 0);
            var expanded = Message(multiline);
            Assert.Greater(expanded.worldBound.height, message.worldBound.height * 2);
            Assert.LessOrEqual(expanded.worldBound.yMax, expanded.parent.worldBound.yMax - 2);
        }

        [UnityTest]
        public IEnumerator UnityConsoleAppearance_UsesSeverityIconsAndCounts_WithClearOnTheLeft()
        {
            window.Log("Info");
            window.Log("Warning", LogType.Warning);
            window.Log("Error", LogType.Error);
            window.Log("Exception", LogType.Exception);
            window.Log("Assert", LogType.Assert);
            window.ShowConsole();
            yield return WaitFor(() => Message("Assert")?.worldBound.width > 0);
            var toolbar = window.rootVisualElement.Q("tableConsoleToolbar");
            Assert.IsInstanceOf<Toolbar>(toolbar);
            Assert.AreEqual("tableConsoleClear", toolbar.Children().First().name);
            Assert.LessOrEqual(toolbar.resolvedStyle.height, 24);
            Assert.AreEqual("1", toolbar.Q<Label>("tableConsoleLevelCount0").text);
            Assert.AreEqual("1", toolbar.Q<Label>("tableConsoleLevelCount1").text);
            Assert.AreEqual("3", toolbar.Q<Label>("tableConsoleLevelCount2").text);
            foreach (var message in Messages.Query<Label>("consoleMessage").ToList())
                Assert.IsNotNull(message.parent.Q<Image>("consoleIcon").image, message.text);
            window.CreateGUI();
            yield return WaitFor(() => Message("Assert")?.worldBound.width > 0);
            Assert.AreEqual("3", window.rootVisualElement.Q<Label>("tableConsoleLevelCount2").text);
            window.ClearConsole();
            foreach (var label in window.rootVisualElement.Q("tableConsoleLevels").Query<Label>().ToList()) Assert.AreEqual("0", label.text);
        }

        [UnityTest]
        public IEnumerator ShortHistory_GrowsUpFromBottom_AndEmptyStateIsSingleAndCentered()
        {
            window.ShowConsole();
            var output = window.rootVisualElement.Q("tableConsoleOutput");
            var empty = window.rootVisualElement.Q<Label>("tableConsoleEmpty");
            yield return WaitFor(() => output.worldBound.height > 50);
            Assert.AreEqual(DisplayStyle.None, Messages.resolvedStyle.display, "The built-in empty list must not overlap the empty state.");
            Assert.AreEqual(DisplayStyle.Flex, empty.resolvedStyle.display);
            Assert.AreEqual(output.worldBound.center.y, empty.worldBound.center.y, 1);
            window.Log("First bottom message");
            yield return WaitFor(() => Message("First bottom message")?.worldBound.width > 0
                && Mathf.Abs(Message("First bottom message").parent.worldBound.yMax - output.worldBound.yMax) < 2);
            var firstY = Message("First bottom message").parent.worldBound.yMin;
            Assert.AreEqual(DisplayStyle.None, empty.resolvedStyle.display);
            window.Log("Second bottom message\nAnother line");
            yield return WaitFor(() => Message("Second bottom message\nAnother line")?.worldBound.width > 0
                && Mathf.Abs(Message("Second bottom message\nAnother line").parent.worldBound.yMax - output.worldBound.yMax) < 2);
            Assert.Less(Message("First bottom message").parent.worldBound.yMin, firstY - 20);
            Assert.LessOrEqual(Message("First bottom message").parent.worldBound.yMax,
                Message("Second bottom message\nAnother line").parent.worldBound.yMin + 1);
            window.ClearConsole();
            yield return null;
            Assert.AreEqual(DisplayStyle.None, Messages.resolvedStyle.display);
            Assert.AreEqual(DisplayStyle.Flex, empty.resolvedStyle.display);
            window.Log("After clear");
            yield return WaitFor(() => Message("After clear")?.worldBound.width > 0
                && Mathf.Abs(Message("After clear").parent.worldBound.yMax - output.worldBound.yMax) < 2);
        }

        [UnityTest]
        public IEnumerator ShowOnLog_PersistsAndCanBeDisabled_AndResizePersists()
        {
            window.ShowConsole();
            yield return WaitFor(() => window.rootVisualElement.Q("tableConsole").worldBound.height > 100);
            Action(window.rootVisualElement.Q<ToolbarMenu>("tableConsoleSettings"), "Show console on log").Execute();
            window.ShowConsole(false);
            window.Log("Open automatically");
            Assert.IsTrue(window.ConsoleVisible);
            Assert.IsTrue(EditorPrefs.GetBool(ComponentsTableWindow.ConsoleShowOnLogPreferenceKey));
            var handle = window.rootVisualElement.Q("tableConsoleResize");
            var start = handle.worldBound.center;
            var initialHeight = window.rootVisualElement.Q("tableConsole").worldBound.height;
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = start })) handle.SendEvent(down);
            using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, button = 0, mousePosition = start - new Vector2(0, 80) })) handle.SendEvent(move);
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = start - new Vector2(0, 80) })) handle.SendEvent(up);
            yield return WaitFor(() => window.rootVisualElement.Q("tableConsole").worldBound.height > initialHeight + 70);
            Assert.AreEqual(initialHeight + 80, EditorPrefs.GetFloat(ComponentsTableWindow.ConsoleHeightPreferenceKey), 1);
            window.CreateGUI();
            yield return WaitFor(() => window.rootVisualElement.Q("tableConsole").worldBound.height > initialHeight + 70);
            window.ShowConsole(false);
            window.Log("After rebuild");
            Assert.IsTrue(window.ConsoleVisible);
            Action(window.rootVisualElement.Q<ToolbarMenu>("tableConsoleSettings"), "Show console on log").Execute();
            window.ShowConsole(false);
            window.Log("Stay hidden");
            Assert.IsFalse(window.ConsoleVisible);
        }

        [UnityTest]
        public IEnumerator Console_RemainsReadableAndInsideTheWindow_AcrossThemesAndSmallLayout()
        {
            var key = ComponentsTableThemes.PreferenceKey;
            var hadTheme = EditorPrefs.HasKey(key);
            var previousTheme = ComponentsTableThemes.Current.Id;
            try
            {
                window.position = new Rect(80, 80, 800, 400);
                const string text = "Console output\nA second line that can be selected and copied.";
                window.Log(text);
                window.ShowConsole();
                yield return WaitFor(() => Message(text)?.worldBound.width > 0);
                Messages.SetSelection(new[] { 0 });
                foreach (var theme in ComponentsTableThemes.Choices)
                {
                    ComponentsTableThemes.Set(theme.Id);
                    yield return null; yield return null;
                    var message = Message(text);
                    var item = message.parent;
                    while (item != null && !item.ClassListContains("unity-collection-view__item")) item = item.parent;
                    Assert.IsNotNull(item);
                    var textColor = message.resolvedStyle.color;
                    var background = item.resolvedStyle.backgroundColor;
                    var contrast = Mathf.Abs(textColor.grayscale - background.grayscale);
                    Assert.Greater(contrast, 0.3f, theme.Label + " must keep selected console text readable.");
                    Assert.Greater(message.parent.Q<Image>("consoleIcon").tintColor.grayscale, 0.9f,
                        "Selected log icons stay visible on the blue background.");
                    if (theme.Light)
                        Assert.Less(window.rootVisualElement.Q("tableConsoleLevels").Q<Image>().tintColor.grayscale, 0.6f,
                            "Log icons must not remain white in the light theme.");
                    var panel = window.rootVisualElement.Q("tableConsole").worldBound;
                    var toolbar = window.rootVisualElement.Q("tableConsoleToolbar").worldBound;
                    var buttons = window.rootVisualElement.Q("tableConsoleToolbar").Children().Where(child => child.ClassListContains("acmp-button")).ToArray();
                    foreach (var button in buttons)
                    {
                        Assert.GreaterOrEqual(button.worldBound.yMin, toolbar.yMin, theme.Label);
                        Assert.LessOrEqual(button.worldBound.yMax, toolbar.yMax, theme.Label);
                        Assert.AreEqual(buttons[0].worldBound.center.y, button.worldBound.center.y, 0.5f, theme.Label);
                    }
                    var bottom = window.rootVisualElement.Q("tableStatusBar").worldBound;
                    Assert.LessOrEqual(toolbar.yMax, panel.yMax);
                    Assert.LessOrEqual(panel.yMax, bottom.yMin + 1);
                    Assert.LessOrEqual(bottom.yMax, window.rootVisualElement.worldBound.yMax + 1);
                    Assert.Greater(message.worldBound.height, 24, "Multiline text must remain visible.");
                }
            }
            finally
            {
                ComponentsTableThemes.Set(previousTheme);
                if (!hadTheme) EditorPrefs.DeleteKey(key);
            }
        }

        private static DropdownMenuAction Action(ToolbarMenu menu, string name)
        {
            var action = menu.menu.MenuItems().OfType<DropdownMenuAction>().Single(item => item.name == name);
            action.UpdateActionStatus(null);
            Assert.IsFalse((action.status & DropdownMenuAction.Status.Disabled) != 0);
            return action;
        }
        private static void Click(Button button)
        {
            using (var down = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(down);
            using (var up = MouseUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = button.worldBound.center })) button.SendEvent(up);
        }
        private static IEnumerator WaitFor(Func<bool> condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            var deadline = EditorApplication.timeSinceStartup + 8;
            while (!condition() && EditorApplication.timeSinceStartup < deadline) yield return null;
            Assert.IsTrue(condition(), "Console state at line " + line);
        }
    }
}
