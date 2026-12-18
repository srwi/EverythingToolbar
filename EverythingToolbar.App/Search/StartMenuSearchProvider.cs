using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    public sealed class StartMenuSearchProvider : ISearchProvider
    {
        private readonly IStartMenuCatalog _catalog;
        private readonly ISettingsPages _pages;
        private readonly ISettings _settings;
        private readonly StartMenuSorting _sorting = new();

        public StartMenuSearchProvider(IStartMenuCatalog catalog, ISettingsPages pages, ISettings settings)
        {
            _catalog = catalog;
            _pages = pages;
            _settings = settings;
            Descriptor = new(
                [ResultColumn.Name, ResultColumn.Type],
                new SearchBehavior(RefreshOnShow: true, SupportsSynchronousFetch: false),
                _sorting,
                nameof(ISettings.StartMenuDetailsColumns),
                s => s.StartMenuDetailsColumns,
                (s, columns) => s.StartMenuDetailsColumns = columns,
                [
                    new([
                        new(
                            nameof(ISettings.StartMenuShowWindowsSettings),
                            "StartMenuShowWindowsSettings",
                            s => s.StartMenuShowWindowsSettings,
                            (s, value) => s.StartMenuShowWindowsSettings = value
                        ),
                    ]),
                ],
                []
            );

            if (_settings.IsStartMenuFilterEnabled)
                Preload();

            _settings.PropertyChanged += (_, e) =>
            {
                if (
                    (
                        e.PropertyName == nameof(ISettings.IsStartMenuFilterEnabled)
                        || e.PropertyName == nameof(ISettings.StartMenuShowWindowsSettings)
                    ) && _settings.IsStartMenuFilterEnabled
                )
                    Preload();
            };
        }

        private void Preload()
        {
            _ = _catalog.GetApplicationsAsync();
            if (_settings.StartMenuShowWindowsSettings)
                _ = _pages.GetPagesAsync();
        }

        public SearchSource Source => SearchSource.StartMenu;

        public SearchProviderDescriptor Descriptor { get; }

        public IItemsProvider<SearchResultItem> CreateQuery(SearchState state) =>
            new StartMenuItemsProvider(
                _catalog,
                _pages,
                state.SearchTerm,
                _settings.StartMenuShowWindowsSettings,
                _sorting.Key,
                _sorting.IsDescending
            );
    }
}
