using System;
using System.Collections.Generic;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    public sealed record SearchProviderDescriptor(
        IReadOnlyList<ResultColumn> SupportedColumns,
        IReadOnlyDictionary<ResultColumn, SortBy> SortKeys,
        string ColumnsSetting,
        Func<ISettings, string> ReadColumns,
        Action<ISettings, string> WriteColumns
    );

    public sealed class SearchProviderFactory(
        IEverythingClient everything,
        IStartMenuCatalog catalog,
        ISettingsPages pages
    )
    {
        private static readonly SearchProviderDescriptor Everything = new(
            [
                ResultColumn.Name,
                ResultColumn.Type,
                ResultColumn.Path,
                ResultColumn.Size,
                ResultColumn.Extension,
                ResultColumn.DateModified,
            ],
            new Dictionary<ResultColumn, SortBy>
            {
                [ResultColumn.Name] = SortBy.Name,
                [ResultColumn.Path] = SortBy.Path,
                [ResultColumn.Size] = SortBy.Size,
                [ResultColumn.Extension] = SortBy.Extension,
                [ResultColumn.DateModified] = SortBy.DateModified,
            },
            nameof(ISettings.DetailsColumns),
            settings => settings.DetailsColumns,
            (settings, columns) => settings.DetailsColumns = columns
        );

        private static readonly SearchProviderDescriptor StartMenu = new(
            [ResultColumn.Name, ResultColumn.Type],
            new Dictionary<ResultColumn, SortBy>(),
            nameof(ISettings.StartMenuDetailsColumns),
            settings => settings.StartMenuDetailsColumns,
            (settings, columns) => settings.StartMenuDetailsColumns = columns
        );

        public static SearchProviderDescriptor Describe(SearchSource source) =>
            source switch
            {
                SearchSource.Everything => Everything,
                SearchSource.StartMenu => StartMenu,
                _ => throw new ArgumentOutOfRangeException(nameof(source)),
            };

        public IItemsProvider<SearchResultItem> Create(SearchState state) =>
            state.Filter.Source switch
            {
                SearchSource.Everything => new EverythingItemsProvider(everything, state.BuildSearchQuery()),
                SearchSource.StartMenu => new StartMenuItemsProvider(catalog, pages, state.SearchTerm),
                _ => throw new ArgumentOutOfRangeException(nameof(state.Filter.Source)),
            };
    }
}
