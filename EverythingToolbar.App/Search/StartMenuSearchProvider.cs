using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    public sealed class StartMenuSearchProvider(IStartMenuCatalog catalog, ISettingsPages pages, ISettings settings)
        : ISearchProvider
    {
        public SearchSource Source => SearchSource.StartMenu;

        public SearchProviderDescriptor Descriptor { get; } =
            new(
                [ResultColumn.Name, ResultColumn.Type],
                new SearchBehavior(RefreshOnShow: true, SupportsSynchronousFetch: false, ReuseResults: false),
                null,
                nameof(ISettings.StartMenuDetailsColumns),
                settings => settings.StartMenuDetailsColumns,
                (settings, columns) => settings.StartMenuDetailsColumns = columns,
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

        public IItemsProvider<SearchResultItem> CreateQuery(SearchState state) =>
            new StartMenuItemsProvider(catalog, pages, state.SearchTerm, settings.StartMenuShowWindowsSettings);
    }
}
