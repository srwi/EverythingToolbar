using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    public sealed class EverythingSearchProvider(
        IEverythingClient everything,
        EverythingQueryBuilder queries,
        EverythingSorting sorting
    ) : ISearchProvider
    {
        public SearchSource Source => SearchSource.Everything;

        public SearchProviderDescriptor Descriptor { get; } =
            new(
                [
                    ResultColumn.Name,
                    ResultColumn.Type,
                    ResultColumn.Path,
                    ResultColumn.Size,
                    ResultColumn.Extension,
                    ResultColumn.DateModified,
                ],
                new SearchBehavior(RefreshOnShow: false, SupportsSynchronousFetch: true, ReuseResults: true),
                sorting,
                nameof(ISettings.DetailsColumns),
                settings => settings.DetailsColumns,
                (settings, columns) => settings.DetailsColumns = columns,
                [
                    new([
                        new(
                            nameof(ISettings.IsMatchCase),
                            "SettingsMatchCase",
                            s => s.IsMatchCase,
                            (s, value) => s.IsMatchCase = value
                        ),
                        new(
                            nameof(ISettings.IsMatchDiacritics),
                            "SettingsMatchDiacritics",
                            s => s.IsMatchDiacritics,
                            (s, value) => s.IsMatchDiacritics = value,
                            WithoutRegex
                        ),
                        new(
                            nameof(ISettings.IsMatchWholeWord),
                            "SettingsMatchWholeWord",
                            s => s.IsMatchWholeWord,
                            (s, value) => s.IsMatchWholeWord = value,
                            WithoutRegex
                        ),
                        new(
                            nameof(ISettings.IsMatchPath),
                            "SettingsMatchPath",
                            s => s.IsMatchPath,
                            (s, value) => s.IsMatchPath = value
                        ),
                    ]),
                    new(
                        [
                            new(
                                nameof(ISettings.IsMatchPrefix),
                                "SettingsMatchPrefix",
                                s => s.IsMatchPrefix,
                                (s, value) => s.IsMatchPrefix = value,
                                WithoutRegex
                            ),
                            new(
                                nameof(ISettings.IsMatchSuffix),
                                "SettingsMatchSuffix",
                                s => s.IsMatchSuffix,
                                (s, value) => s.IsMatchSuffix = value,
                                WithoutRegex
                            ),
                            new(
                                nameof(ISettings.IsIgnorePunctuation),
                                "SettingsIgnorePunctuation",
                                s => s.IsIgnorePunctuation,
                                (s, value) => s.IsIgnorePunctuation = value,
                                WithoutRegex
                            ),
                            new(
                                nameof(ISettings.IsIgnoreWhitespace),
                                "SettingsIgnoreWhitespace",
                                s => s.IsIgnoreWhitespace,
                                (s, value) => s.IsIgnoreWhitespace = value,
                                WithoutRegex
                            ),
                        ],
                        () => everything.GetEverythingVersion().Minor >= 5
                    ),
                    new([
                        new(
                            nameof(ISettings.IsRegExEnabled),
                            "SettingsRegularExpressions",
                            s => s.IsRegExEnabled,
                            (s, value) => s.IsRegExEnabled = value
                        ),
                    ]),
                ],
                [nameof(ISettings.IsHideResultOmissions)]
            );

        public IItemsProvider<SearchResultItem> CreateQuery(SearchState state) =>
            new EverythingItemsProvider(everything, queries.Build(state));

        private static bool WithoutRegex(ISettings settings) => !settings.IsRegExEnabled;
    }
}
