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
        private readonly SearchCommands _commands;

        public SearchSession Session { get; }
        public ISettings Settings { get; }

        public SearchResultsViewModel(
            SearchSession session,
            CustomActionService customActions,
            ISettings settings,
            SearchWindowController searchWindowController,
            SearchCommands commands
        )
        {
            Session = session;
            _customActions = customActions;
            Settings = settings;
            _controller = searchWindowController;
            _commands = commands;
        }

        public void RegisterResultsList(Action focusSelected) => _controller.RegisterResultsList(focusSelected);

        public void UnregisterResultsList(Action focusSelected) => _controller.UnregisterResultsList(focusSelected);

        public bool IsDoubleClickToOpen => Settings.IsDoubleClickToOpen;
        public bool IsSystemContextMenuDefault => Settings.IsSystemContextMenuDefault;

        public void HideWindow() => _controller.Hide();

        public bool TryHandleResultsGesture(Key key, Key systemKey, ModifierKeys modifiers) =>
            _commands.TranslateResultsGesture(key, systemKey, modifiers, fromSearchBox: false);

        internal void Activate(SearchResultItem? result, ModifierKeys modifiers) =>
            _commands.Activate(result, modifiers);

        internal void Execute(ResultAction action, SearchResultItem result, string? customCommand = null) =>
            _commands.Execute(action, result, customCommand);

        public List<Rule> LoadCustomActions() => _customActions.Load();
    }
}
