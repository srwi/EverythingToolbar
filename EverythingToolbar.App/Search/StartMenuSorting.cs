using System.Collections.Generic;
using EverythingToolbar.Core.Data;

namespace EverythingToolbar.App.Search
{
    internal enum StartMenuSortBy
    {
        Relevance,
        Name,
        Type,
    }

    internal sealed class StartMenuSorting : ISearchSorting
    {
        private sealed record Option(StartMenuSortBy Key, string LabelKey, ResultColumn? Column = null)
            : SortOption(LabelKey, Column);

        private static readonly Option RelevanceOption = new(StartMenuSortBy.Relevance, "SortByRelevance");
        private static readonly Option NameOption = new(StartMenuSortBy.Name, "SortByName", ResultColumn.Name);
        private static readonly Option TypeOption = new(StartMenuSortBy.Type, "CustomActionsType", ResultColumn.Type);

        private Option _option = RelevanceOption;
        private bool _descending;

        public IReadOnlyList<SortOption> Options { get; } = [RelevanceOption, NameOption, TypeOption];

        internal StartMenuSortBy Key => _option.Key;
        internal bool IsDescending => _descending;

        public SortOrder Current(Filter filter) => new(_option, _descending);

        public bool IsSortSetting(string setting) => false;

        public void ResetOverrides()
        {
            _option = RelevanceOption;
            _descending = false;
        }

        public bool TrySet(Filter filter, SortOption? option, bool? descending)
        {
            if (option != null)
            {
                if (option is not Option startMenuOption)
                    return false;
                _option = startMenuOption;
            }

            if (descending is { } direction)
                _descending = direction;

            return true;
        }
    }
}
