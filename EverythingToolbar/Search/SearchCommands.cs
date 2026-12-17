using System.Windows.Input;
using EverythingToolbar.Core.Data;
using EverythingToolbar.ViewModels;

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
        private readonly SearchOptionsViewModel _options;

        public SearchCommands(
            SearchSession session,
            SearchResultActions actions,
            CustomActionService customActions,
            SearchWindowController controller,
            ISettings settings,
            SearchState searchState,
            SearchOptionsViewModel options
        )
        {
            _options = options;
            _session = session;
            _actions = actions;
            _customActions = customActions;
            _controller = controller;
            _settings = settings;
            _searchState = searchState;
        }

        public bool TranslateResultsGesture(Key key, Key systemKey, ModifierKeys modifiers, bool fromSearchBox)
        {
            if (key == Key.Enter || (systemKey == Key.Enter && modifiers == ModifierKeys.Alt))
            {
                if (_session.SelectedResult == null && modifiers == ModifierKeys.None)
                {
                    _session.MoveDown();
                    SyncFocusToSelection();
                }
                else
                    Activate(_session.SelectedResult, modifiers);
                return true;
            }

            if (!fromSearchBox)
            {
                ResultAction? action = (key, modifiers) switch
                {
                    (Key.Space, _) => ResultAction.Preview,
                    (Key.C, ModifierKeys.Control | ModifierKeys.Shift) => ResultAction.CopyPath,
                    (Key.C, ModifierKeys.Control) => ResultAction.CopyFile,
                    _ => null,
                };
                if (action.HasValue)
                {
                    Execute(action.Value, _session.SelectedResult);
                    return true;
                }
            }

            if (modifiers == ModifierKeys.Control && _options.TryToggle(key))
                return true;

            if (modifiers == ModifierKeys.Control && key is >= Key.D0 and <= Key.D9)
            {
                var index = key == Key.D0 ? 9 : key - Key.D1;
                _searchState.SelectFilterFromIndex(index);
                return true;
            }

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

        private static bool CanArrowNavigate(ModifierKeys modifiers, bool fromSearchBox) =>
            !fromSearchBox || modifiers == ModifierKeys.None;

        private bool CanHomeEndNavigate(ModifierKeys modifiers, bool fromSearchBox) =>
            !fromSearchBox || (modifiers != ModifierKeys.Shift && _settings.IsHomeEndNavigateResults);

        private void SyncFocusToSelection()
        {
            if (_session.KeepSearchBoxFocused)
                return;

            if (_session.SelectedIndex < 0)
                _controller.FocusSearchBox();
            else
                _controller.FocusSelectedResult();
        }

        internal void Activate(SearchResultItem? result, ModifierKeys modifiers)
        {
            ResultAction? action = modifiers switch
            {
                ModifierKeys.None => ResultAction.Open,
                ModifierKeys.Control => ResultAction.OpenPath,
                ModifierKeys.Shift => ResultAction.ShowInEverything,
                ModifierKeys.Alt => ResultAction.Properties,
                ModifierKeys.Control | ModifierKeys.Shift => ResultAction.RunAsAdmin,
                _ => null,
            };
            if (action.HasValue)
                Execute(action.Value, result);
        }

        internal void Execute(ResultAction action, SearchResultItem? result, string? customCommand = null)
        {
            if (!ResultActions.CanExecute(action, result))
                return;

            if (result is LaunchResult launch)
            {
                if (!_actions.Open(launch))
                    return;
            }
            else if (result is SearchResult file)
            {
                switch (action)
                {
                    case ResultAction.Open:
                        if (!_customActions.TryRun(file))
                            _actions.Open(file);
                        break;
                    case ResultAction.OpenPath:
                        _actions.OpenPath(file);
                        break;
                    case ResultAction.RunAsAdmin:
                        _actions.RunAsAdmin(file);
                        break;
                    case ResultAction.OpenWith when customCommand != null:
                        _customActions.TryRun(file, customCommand);
                        return;
                    case ResultAction.OpenWith:
                        _actions.OpenWith(file);
                        break;
                    case ResultAction.ShowInEverything:
                        _actions.ShowInEverything(file);
                        break;
                    case ResultAction.Properties:
                        _actions.ShowProperties(file);
                        break;
                    case ResultAction.CopyPath:
                        _actions.CopyPathToClipboard(file);
                        return;
                    case ResultAction.CopyFileName:
                        _actions.CopyFileNameToClipboard(file);
                        return;
                    case ResultAction.CopyFile:
                        _actions.CopyToClipboard(file);
                        return;
                    case ResultAction.WindowsContextMenu:
                        _actions.ShowWindowsContextMenu(file);
                        return;
                    case ResultAction.Preview:
                        _actions.Preview(file);
                        return;
                    default:
                        return;
                }
            }

            _controller.Hide();
            _session.ClearSelection();
        }
    }
}
