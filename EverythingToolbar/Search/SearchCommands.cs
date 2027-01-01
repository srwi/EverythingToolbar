using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using EverythingToolbar.Core.Data;

namespace EverythingToolbar.Search
{
    public sealed class SearchCommands
    {
        private readonly SearchSession _session;
        private readonly SearchResultActions _actions;
        private readonly CustomActionService _customActions;
        private readonly SearchWindowController _controller;
        private readonly ISettings _settings;
        private readonly SearchState _searchState;
        private readonly IRelayCommand _showOpenWithMenuCommand;

        public IRelayCommand OpenCommand { get; }
        public IRelayCommand OpenPathCommand { get; }
        public IRelayCommand RunAsAdminCommand { get; }
        public IRelayCommand OpenWithCommand { get; }
        public IRelayCommand ShowInEverythingCommand { get; }
        public IRelayCommand CopyCommand { get; }
        public IRelayCommand CopyPathCommand { get; }
        public IRelayCommand CopyFileNameCommand { get; }
        public IRelayCommand ShowPropertiesCommand { get; }
        public IRelayCommand ShowWindowsContextMenuCommand { get; }
        public IRelayCommand PreviewCommand { get; }

        public SearchCommands(
            SearchSession session,
            SearchResultActions actions,
            CustomActionService customActions,
            SearchWindowController controller,
            ISettings settings,
            SearchState searchState
        )
        {
            _session = session;
            _actions = actions;
            _customActions = customActions;
            _controller = controller;
            _settings = settings;
            _searchState = searchState;

            OpenCommand = new RelayCommand(() => ActMany(RunOrOpen, hide: true), HasSelection);
            OpenPathCommand = new RelayCommand(() => ActMany(_actions.OpenPath, hide: true), HasSelection);
            RunAsAdminCommand = new RelayCommand(() => ActMany(_actions.RunAsAdmin, hide: true), CanRunAsAdmin);
            OpenWithCommand = new RelayCommand(() => ActSingle(_actions.OpenWith, hide: true), HasSingleSelection);
            _showOpenWithMenuCommand = new RelayCommand(_controller.ShowOpenWithMenu, HasSelection);
            ShowInEverythingCommand = new RelayCommand(
                () => ActSingle(_actions.ShowInEverything, hide: true),
                HasSingleSelection
            );
            CopyCommand = new RelayCommand(() => ActMany(_actions.CopyToClipboard, hide: false), HasSelection);
            CopyPathCommand = new RelayCommand(() => ActMany(_actions.CopyPathToClipboard, hide: false), HasSelection);
            CopyFileNameCommand = new RelayCommand(
                () => ActMany(_actions.CopyFileNameToClipboard, hide: false),
                HasSelection
            );
            ShowPropertiesCommand = new RelayCommand(() => ActMany(_actions.ShowProperties, hide: true), HasSelection);
            ShowWindowsContextMenuCommand = new RelayCommand(
                () => ActMany(_actions.ShowWindowsContextMenu, hide: false),
                HasSelection
            );
            PreviewCommand = new RelayCommand(() => ActSingle(_actions.Preview, hide: false), HasSingleSelection);

            _session.PropertyChanged += OnSessionPropertyChanged;
        }

        public bool TranslateResultsGesture(Key key, Key systemKey, ModifierKeys modifiers, bool fromSearchBox)
        {
            if (key == Key.Enter && modifiers == ModifierKeys.None && !OpenCommand.CanExecute(null))
            {
                _session.MoveDown();
                SyncFocusToSelection();
                return true;
            }

            Key actionKey = key == Key.System ? systemKey : key;
            IRelayCommand? command = (actionKey, modifiers) switch
            {
                (Key.Enter, ModifierKeys.None) => OpenCommand,
                (Key.Enter, ModifierKeys.Control) => OpenPathCommand,
                (Key.Enter, ModifierKeys.Shift) => ShowInEverythingCommand,
                (Key.Enter, ModifierKeys.Control | ModifierKeys.Shift) => RunAsAdminCommand,
                (Key.Enter, ModifierKeys.Alt) => ShowPropertiesCommand,
                (Key.O, ModifierKeys.Control | ModifierKeys.Shift) => _showOpenWithMenuCommand,
                _ => null,
            };
            if (command != null)
            {
                if (command.CanExecute(null))
                    command.Execute(null);
                return true;
            }

            if (TranslateWindowGesture(key, systemKey, modifiers))
                return true;

            if (key == Key.Tab && modifiers is ModifierKeys.None or ModifierKeys.Shift)
            {
                _searchState.CycleFilters(modifiers == ModifierKeys.Shift ? -1 : 1);
                return true;
            }

            switch (key)
            {
                case Key.Up when CanArrowNavigate(modifiers, fromSearchBox):
                    _session.MoveUp();
                    break;
                case Key.Down when CanArrowNavigate(modifiers, fromSearchBox):
                    _session.MoveDown();
                    break;
                case Key.PageUp when CanArrowNavigate(modifiers, fromSearchBox):
                    _session.PageUp();
                    break;
                case Key.PageDown when CanArrowNavigate(modifiers, fromSearchBox):
                    _session.PageDown();
                    break;
                case Key.Home when CanHomeEndNavigate(modifiers, fromSearchBox):
                    _session.SelectFirst();
                    break;
                case Key.End when CanHomeEndNavigate(modifiers, fromSearchBox):
                    _session.SelectLast();
                    break;
                default:
                    return false;
            }

            SyncFocusToSelection();
            return true;
        }

        public bool TranslateWindowGesture(Key key, Key systemKey, ModifierKeys modifiers)
        {
            if (modifiers == ModifierKeys.Control && key == Key.I)
            {
                _settings.IsMatchCase = !_settings.IsMatchCase;
                return true;
            }
            if (modifiers == ModifierKeys.Control && key == Key.M)
            {
                if (!_settings.IsRegExEnabled)
                    _settings.IsMatchDiacritics = !_settings.IsMatchDiacritics;
                return true;
            }
            if (modifiers == ModifierKeys.Control && key == Key.B)
            {
                if (!_settings.IsRegExEnabled)
                    _settings.IsMatchWholeWord = !_settings.IsMatchWholeWord;
                return true;
            }
            if (modifiers == ModifierKeys.Control && key == Key.U)
            {
                _settings.IsMatchPath = !_settings.IsMatchPath;
                return true;
            }
            if (modifiers == ModifierKeys.Control && key == Key.R)
            {
                _settings.IsRegExEnabled = !_settings.IsRegExEnabled;
                return true;
            }
            if (modifiers == ModifierKeys.Control && key == Key.P)
            {
                _controller.OpenSettingsWindow();
                return true;
            }
            if ((key == Key.P || systemKey == Key.P) && modifiers == ModifierKeys.Alt)
            {
                _settings.IsPreviewPaneEnabled = !_settings.IsPreviewPaneEnabled;
                return true;
            }
            if ((key == Key.D || systemKey == Key.D) && modifiers == ModifierKeys.Alt)
            {
                _controller.FocusSearchBox();
                return true;
            }
            if (key == Key.F5 && modifiers == ModifierKeys.None)
            {
                _session.Refresh();
                return true;
            }

            if (modifiers == ModifierKeys.Control && key is >= Key.D0 and <= Key.D9)
            {
                int index = key == Key.D0 ? 9 : key - Key.D1;
                _searchState.SelectFilterFromIndex(index);
                return true;
            }

            return false;
        }

        private bool CanArrowNavigate(ModifierKeys modifiers, bool fromSearchBox)
        {
            if (fromSearchBox)
                return modifiers == ModifierKeys.None;

            if (_settings.IsDoubleClickToOpen && modifiers.HasFlag(ModifierKeys.Shift))
                return false;

            return true;
        }

        private bool CanHomeEndNavigate(ModifierKeys modifiers, bool fromSearchBox)
        {
            if (fromSearchBox)
                return !modifiers.HasFlag(ModifierKeys.Shift) && _settings.IsHomeEndNavigateResults;

            if (_settings.IsDoubleClickToOpen && modifiers.HasFlag(ModifierKeys.Shift))
                return false;

            return true;
        }

        private void SyncFocusToSelection()
        {
            if (_session.KeepSearchBoxFocused)
                return;

            if (_session.SelectedIndex < 0)
                _controller.FocusSearchBox();
            else
                _controller.FocusSelectedResult();
        }

        private bool HasSelection() => _session.SelectedCount > 0;

        private bool HasSingleSelection() => _session.SelectedCount == 1;

        private bool CanRunAsAdmin()
        {
            IReadOnlyList<SearchResult> items = _session.SelectedResults;
            return items.Count > 0
                && items.All(item =>
                    item.IsFile
                    && (
                        item.FullPathAndFileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                        || item.FullPathAndFileName.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)
                        || item.FullPathAndFileName.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)
                    )
                );
        }

        private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(SearchSession.SelectedResults))
                return;

            OpenCommand.NotifyCanExecuteChanged();
            OpenPathCommand.NotifyCanExecuteChanged();
            RunAsAdminCommand.NotifyCanExecuteChanged();
            OpenWithCommand.NotifyCanExecuteChanged();
            ShowInEverythingCommand.NotifyCanExecuteChanged();
            CopyCommand.NotifyCanExecuteChanged();
            CopyPathCommand.NotifyCanExecuteChanged();
            CopyFileNameCommand.NotifyCanExecuteChanged();
            ShowPropertiesCommand.NotifyCanExecuteChanged();
            ShowWindowsContextMenuCommand.NotifyCanExecuteChanged();
            PreviewCommand.NotifyCanExecuteChanged();
        }

        private void RunOrOpen(IReadOnlyList<SearchResult> items)
        {
            foreach (SearchResult item in items)
            {
                if (!_customActions.TryRun(item))
                    _actions.Open(item);
            }
        }

        private void ActMany(Action<IReadOnlyList<SearchResult>> action, bool hide)
        {
            IReadOnlyList<SearchResult> items = _session.SelectedResults;
            if (items.Count == 0)
                return;

            action(items);
            FinishAction(hide);
        }

        private void ActSingle(Action<SearchResult> action, bool hide)
        {
            IReadOnlyList<SearchResult> items = _session.SelectedResults;
            if (items.Count != 1)
                return;

            action(items[0]);
            FinishAction(hide);
        }

        private void FinishAction(bool hide)
        {
            if (!hide)
                return;

            _controller.Hide();
            _session.ClearSelection();
        }
    }
}
