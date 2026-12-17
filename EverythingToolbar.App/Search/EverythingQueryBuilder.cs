using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    public sealed class EverythingQueryBuilder(
        IEverythingClient everything,
        ISettings settings,
        FilterProvider filters,
        EverythingSorting sorting
    )
    {
        public SearchQuery Build(SearchState state) =>
            new(
                BuildSearchTerm(state),
                sorting.GetKey(state.Filter),
                sorting.IsDescending(state.Filter),
                settings.IsMatchCase,
                settings.IsMatchPath,
                settings.IsMatchWholeWord,
                settings.IsRegExEnabled,
                settings.IsHideResultOmissions
            );

        private string ApplyMacros(string searchTerm)
        {
            var result = searchTerm;

            foreach (var f in filters.Filters)
            {
                if (string.IsNullOrEmpty(f.Macro))
                    continue;

                result = result.Replace(f.Macro + ":", f.Search + " ");
            }

            // The SDK does not support quot:, gt: or lt:.
            return result.Replace("apos:", "'").Replace("amp:", "&");
        }

        private string BuildSearchTerm(SearchState state)
        {
            var supportsEverything15 = everything.GetEverythingVersion().Minor >= 5;
            // The filter prefix comes first so the filter's own match settings aren't overridden by
            // the global modifiers below. Its search text starts from Everything's defaults, hence
            // the false values.
            var rawSearchTerm =
                state.Filter.GetSearchPrefix(
                    settings.IsMatchCase,
                    settings.IsMatchWholeWord,
                    settings.IsMatchPath,
                    settings.IsRegExEnabled,
                    false,
                    false,
                    false,
                    false,
                    false,
                    supportsEverything15
                ) + GetGlobalModifierPrefix(state.SearchTerm, supportsEverything15);
            return ApplyMacros(rawSearchTerm);
        }

        private string GetGlobalModifierPrefix(string searchTerm, bool supportsEverything15)
        {
            if (settings.IsRegExEnabled)
                return searchTerm;

            var modifiers = "";

            if (settings.IsMatchDiacritics)
                modifiers += "diacritics:";

            if (supportsEverything15)
            {
                if (settings.IsMatchPrefix)
                    modifiers += "prefix:";
                if (settings.IsMatchSuffix)
                    modifiers += "suffix:";
                if (settings.IsIgnorePunctuation)
                    modifiers += "ignore-punctuation:";
                if (settings.IsIgnoreWhitespace)
                    modifiers += "ignore-whitespace:";
            }

            if (string.IsNullOrEmpty(modifiers) || string.IsNullOrEmpty(searchTerm))
                return searchTerm;

            return $"{modifiers}<{searchTerm}>";
        }
    }
}
