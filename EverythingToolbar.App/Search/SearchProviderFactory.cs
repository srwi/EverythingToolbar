using System;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    public sealed class SearchProviderFactory(
        IEverythingClient everything,
        IStartMenuCatalog catalog,
        ISettingsPages pages
    )
    {
        public IItemsProvider<SearchResultItem> Create(SearchState state) =>
            state.Filter.Source switch
            {
                SearchSource.Everything => new EverythingItemsProvider(everything, state.BuildSearchQuery()),
                SearchSource.StartMenu => new StartMenuItemsProvider(catalog, pages, state.SearchTerm),
                _ => throw new ArgumentOutOfRangeException(nameof(state.Filter.Source)),
            };
    }
}
