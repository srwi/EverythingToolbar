using System;
using System.Collections.Generic;
using System.Windows.Input;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Search;

namespace EverythingToolbar.ViewModels
{
    public sealed class SearchResultsViewModel
    {
        private readonly CustomActionService _customActions;
        private readonly SearchWindowController _controller;
        private readonly EverythingSearchLauncher _launcher;

        public SearchSession Session { get; }
        public ISettings Settings { get; }
        public SearchCommands Commands { get; }

        public SearchResultsViewModel(
            SearchSession session,
            CustomActionService customActions,
            ISettings settings,
            SearchWindowController searchWindowController,
            SearchCommands commands,
            EverythingSearchLauncher launcher
        )
        {
            Session = session;
            _customActions = customActions;
            Settings = settings;
            _controller = searchWindowController;
            Commands = commands;
            _launcher = launcher;
        }

        public void StartEverything()
        {
            if (_launcher.TryStartEverything())
                Session.NotifyEverythingStarting();
        }

        public void RegisterResultsList(Action focusSelected) => _controller.RegisterResultsList(focusSelected);

        public void UnregisterResultsList(Action focusSelected) => _controller.UnregisterResultsList(focusSelected);

        public bool IsDoubleClickToOpen => Settings.IsDoubleClickToOpen;
        public bool IsSystemContextMenuDefault => Settings.IsSystemContextMenuDefault;

        public void HideWindow() => _controller.Hide();

        public bool TryHandleResultsGesture(Key key, Key systemKey, ModifierKeys modifiers) =>
            Commands.TranslateResultsGesture(key, systemKey, modifiers, fromSearchBox: false);

        public List<Rule> GetMatchingCustomActions(IReadOnlyList<SearchResult> items) =>
            _customActions.GetMatchingActions(items);

        public bool TryRunCustomAction(SearchResult item, string command = "") => _customActions.TryRun(item, command);
    }
}
