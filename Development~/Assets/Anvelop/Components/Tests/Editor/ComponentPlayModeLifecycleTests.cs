using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Anvelop.Components.Editor;
using Anvelop.Components.Samples;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Anvelop.Components.Tests
{
    public sealed class ComponentPlayModeLifecycleTests
    {
        [Serializable]
        public sealed class Injectable : IInjectableComponent { }

        private bool _previousOptionsEnabled;
        private EnterPlayModeOptions _previousOptions;
        private bool _hadFilters;
        private string _previousFilters;
        private readonly List<IDisposable> _registrations = new List<IDisposable>();
        private ComponentsTableWindow _window;
        private int _menuChanges;
        private int _toolbarChanges;
        private int _filterChanges;

        [SetUp]
        public void SetUp()
        {
            _previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            _previousOptions = EditorSettings.enterPlayModeOptions;
            _hadFilters = EditorPrefs.HasKey(ComponentTableSavedFilters.PreferenceKey);
            _previousFilters = EditorPrefs.GetString(ComponentTableSavedFilters.PreferenceKey, "");
            ComponentsTableExtensions.Changed += MenuChanged;
            ComponentsTableExtensions.ToolbarChanged += ToolbarChanged;
            ComponentTableSavedFilters.Changed += FilterChanged;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (EditorApplication.isPlaying) yield return new ExitPlayMode();
            if (_window != null) _window.Close();
            foreach (var registration in _registrations) registration.Dispose();
            _registrations.Clear();
            ComponentsTableExtensions.Changed -= MenuChanged;
            ComponentsTableExtensions.ToolbarChanged -= ToolbarChanged;
            ComponentTableSavedFilters.Changed -= FilterChanged;
            if (_hadFilters) EditorPrefs.SetString(ComponentTableSavedFilters.PreferenceKey, _previousFilters);
            else EditorPrefs.DeleteKey(ComponentTableSavedFilters.PreferenceKey);
            EditorSettings.enterPlayModeOptions = _previousOptions;
            EditorSettings.enterPlayModeOptionsEnabled = _previousOptionsEnabled;
        }

        private void MenuChanged() => _menuChanges++;
        private void ToolbarChanged() => _toolbarChanges++;
        private void FilterChanged() => _filterChanges++;

        [UnityTest]
        public IEnumerator RepeatedPlay_WithDomainReloadDisabled_PreservesEditorTools()
        {
            var check = CheckRepeatedPlay(EnterPlayModeOptions.DisableDomainReload);
            while (check.MoveNext()) yield return check.Current;
        }

        [UnityTest]
        public IEnumerator RepeatedPlay_WithDomainAndSceneReloadDisabled_PreservesEditorTools()
        {
            var check = CheckRepeatedPlay(EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload);
            while (check.MoveNext()) yield return check.Current;
        }

        private IEnumerator CheckRepeatedPlay(EnterPlayModeOptions options)
        {
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = options;
            var suffix = Guid.NewGuid().ToString("N");
            var menu = "Lifecycle tests/" + suffix;
            var toolbar = "lifecycle." + suffix;
            var cell = "Lifecycle tests/Cells " + suffix;
            var executed = 0;
            _registrations.Add(ComponentsTableExtensions.Register(menu, _ => executed++));
            _registrations.Add(ComponentsTableExtensions.RegisterToolbarButton(toolbar, "Lifecycle", _ => executed++));
            _registrations.Add(ComponentsTableExtensions.RegisterCellCommand(cell, _ => executed++));
            Assert.IsNull(ComponentTableSavedFilters.Save(null, suffix, "before-play", "Lifecycle"));
            var filter = ComponentTableSavedFilters.All().Single(entry => entry.Name == suffix);
            var metadata = ComponentFieldInfo.Get(typeof(Cost), "_amount");
            var ownerScripts = ComponentOwnerTypes.Scripts(false).ToArray();
            var menuDefinitions = ComponentsTableWindow.BuiltInMenuPaths.ToArray();
            var themeDefinitions = ComponentsTableThemes.Choices.ToArray();
            var runtime = new ComponentsContainer();
            var component = runtime.Add<Injectable>();

            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                _window = ScriptableObject.CreateInstance<ComponentsTableWindow>();
                _window.ShowUtility();
                _window.CreateGUI();
            }

            for (var cycle = 0; cycle < 2; cycle++)
            {
                yield return new EnterPlayMode(false);
                Assert.IsTrue(EditorApplication.isPlaying);
                Assert.AreEqual(1, ComponentsTableExtensions.Registered.Count(command => command.Path == menu));
                Assert.AreEqual(1, ComponentsTableExtensions.RegisteredCellCommands.Count(command => command.Path == "Selection/" + cell));
                Assert.AreEqual(1, ComponentsTableExtensions.RegisteredToolbarButtons.Count(command => command.Path == toolbar));
                ComponentsTableExtensions.Registered.Single(command => command.Path == menu).Execute(null);
                ComponentsTableExtensions.RegisteredCellCommands.Single(command => command.Path == "Selection/" + cell).Execute(null);
                ComponentsTableExtensions.RegisteredToolbarButtons.Single(command => command.Path == toolbar).Execute(null);
                Assert.AreEqual((cycle + 1) * 3, executed);
                Assert.AreSame(metadata, ComponentFieldInfo.Get(typeof(Cost), "_amount"));
                CollectionAssert.AreEqual(ownerScripts, ComponentOwnerTypes.Scripts(false));
                CollectionAssert.AreEquivalent(menuDefinitions, ComponentsTableWindow.BuiltInMenuPaths);
                CollectionAssert.AreEqual(themeDefinitions, ComponentsTableThemes.Choices);

                var menuBefore = _menuChanges;
                using (ComponentsTableExtensions.Register(menu + " extra", _ => { }))
                    Assert.AreEqual(menuBefore + 1, _menuChanges, "Editor subscribers must remain registered exactly once.");
                Assert.AreEqual(menuBefore + 2, _menuChanges);
                var toolbarBefore = _toolbarChanges;
                var temporary = toolbar + ".extra";
                using (ComponentsTableExtensions.RegisterToolbarButton(temporary, "Extra", _ => { }))
                {
                    Assert.AreEqual(toolbarBefore + 1, _toolbarChanges);
                    if (_window != null) Assert.IsNotNull(_window.rootVisualElement.Q<Button>("tableToolbarButton:" + temporary));
                }
                Assert.AreEqual(toolbarBefore + 2, _toolbarChanges);
                if (_window != null) Assert.IsNull(_window.rootVisualElement.Q<Button>("tableToolbarButton:" + temporary));

                var injected = new List<object>();
                runtime.Inject(injected.Add);
                CollectionAssert.AreEqual(new object[] { component }, injected, "Each Play session must inject using its current callback.");
                yield return new ExitPlayMode();

                var filterBefore = _filterChanges;
                var previousQuery = ComponentTableSavedFilters.All().Single(entry => entry.Id == filter.Id).Query;
                var query = "after-play-" + cycle;
                Assert.IsNull(ComponentTableSavedFilters.Save(filter.Id, suffix, query, "Lifecycle"));
                Assert.AreEqual(filterBefore + 1, _filterChanges);
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.AreEqual(previousQuery, ComponentTableSavedFilters.All().Single(entry => entry.Id == filter.Id).Query);
                Assert.AreEqual(filterBefore + 2, _filterChanges);
                Undo.PerformRedo();
                Assert.AreEqual(query, ComponentTableSavedFilters.All().Single(entry => entry.Id == filter.Id).Query);
                Assert.AreEqual(filterBefore + 3, _filterChanges);
            }
        }
    }
}
