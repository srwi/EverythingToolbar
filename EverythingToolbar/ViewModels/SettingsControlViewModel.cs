using EverythingToolbar.Core.Data;

namespace EverythingToolbar.ViewModels
{
    public sealed class SettingsControlViewModel
    {
        private readonly ISearchWindowController _controller;
        private readonly SearchState _searchState;

        public ISettings Settings { get; }
        public SearchState SearchState => _searchState;
        public EverythingConnection Connection { get; }

        public SettingsControlViewModel(
            ISearchWindowController searchWindowController,
            ISettings settings,
            EverythingConnection connection,
            SearchState searchState
        )
        {
            _controller = searchWindowController;
            Settings = settings;
            Connection = connection;
            _searchState = searchState;
        }

        public void HideWindow() => _controller.Hide();

        public bool CanSortBy(SortBy sortBy, bool descending) => _searchState.CanSortBy(sortBy, descending);

        public void TogglePreviewPane() => Settings.IsPreviewPaneEnabled = !Settings.IsPreviewPaneEnabled;
    }
}
