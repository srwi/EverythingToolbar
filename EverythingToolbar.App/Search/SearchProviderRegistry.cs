using System;
using System.Collections.Generic;
using System.Linq;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    public sealed record SearchOptionDefinition(
        string Setting,
        string LabelKey,
        Func<ISettings, bool> Read,
        Action<ISettings, bool> Write,
        Func<ISettings, bool>? IsEnabled = null,
        Func<bool>? IsAvailable = null
    );

    public sealed record SearchOptionGroup(
        IReadOnlyList<SearchOptionDefinition> Options,
        Func<bool>? IsAvailable = null
    )
    {
        public IEnumerable<SearchOptionDefinition> AvailableOptions =>
            IsAvailable?.Invoke() == false ? [] : Options.Where(option => option.IsAvailable?.Invoke() != false);
    }

    public record SortOption(string LabelKey, ResultColumn? Column = null);

    public sealed record SortOrder(SortOption Option, bool Descending);

    public interface ISearchSorting
    {
        IReadOnlyList<SortOption> Options { get; }
        SortOrder Current(Filter filter);
        bool TrySet(Filter filter, SortOption? option, bool? descending);
        bool IsSortSetting(string setting);
        void ResetOverrides();
    }

    public sealed record SearchBehavior(bool RefreshOnShow, bool SupportsSynchronousFetch, bool ReuseResults);

    public sealed record SearchProviderDescriptor(
        IReadOnlyList<ResultColumn> SupportedColumns,
        SearchBehavior Behavior,
        ISearchSorting? Sorting,
        string ColumnsSetting,
        Func<ISettings, string> ReadColumns,
        Action<ISettings, string> WriteColumns,
        IReadOnlyList<SearchOptionGroup> SearchOptionGroups,
        IReadOnlyList<string> AdditionalQuerySettings
    )
    {
        public bool AffectsQuery(string setting, ISettings settings) =>
            AdditionalQuerySettings.Contains(setting)
            || (FindOption(setting) is { } option && option.IsEnabled?.Invoke(settings) != false);

        public SearchOptionDefinition? FindOption(string setting)
        {
            foreach (var group in SearchOptionGroups)
            {
                foreach (var option in group.Options)
                {
                    if (option.Setting == setting)
                        return group.IsAvailable?.Invoke() == false || option.IsAvailable?.Invoke() == false
                            ? null
                            : option;
                }
            }
            return null;
        }
    }

    public interface ISearchProvider
    {
        SearchSource Source { get; }
        SearchProviderDescriptor Descriptor { get; }
        IItemsProvider<SearchResultItem> CreateQuery(SearchState state);
    }

    public sealed class SearchProviderRegistry(IEnumerable<ISearchProvider> providers)
    {
        private readonly Dictionary<SearchSource, ISearchProvider> _providers = providers.ToDictionary(p => p.Source);

        public ISearchProvider this[SearchSource source] => _providers[source];
    }
}
