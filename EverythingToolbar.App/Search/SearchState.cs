using System.Collections.Generic;
using System.ComponentModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    public sealed partial class SearchState : ObservableObject
    {
        [ObservableProperty]
        private string _searchTerm = "";

        public SortBy SortBy => (SortBy)_settings.SortBy;
        public SortBy EffectiveSortBy => _useSettingsSortKey ? SortBy : Filter.SortBy ?? SortBy;
        public bool IsSortDescending => _settings.IsSortDescending;
        public bool EffectiveIsSortDescending =>
            _useSettingsSortDirection ? IsSortDescending
            : Filter.SortBy is not null ? Filter.SortDescending
            : IsSortDescending;
        public bool IsMatchCase => _settings.IsMatchCase;
        public bool IsMatchPath => _settings.IsMatchPath;
        public bool IsMatchWholeWord => _settings.IsMatchWholeWord && !UseInlineRegex;
        public bool IsMatchDiacritics => _settings.IsMatchDiacritics;
        public bool IsMatchPrefix => _settings.IsMatchPrefix;
        public bool IsMatchSuffix => _settings.IsMatchSuffix;
        public bool IsIgnorePunctuation => _settings.IsIgnorePunctuation;
        public bool IsIgnoreWhitespace => _settings.IsIgnoreWhitespace;
        public bool IsRegExEnabled => _settings.IsRegExEnabled && !IsHideHiddenResults;
        public bool IsHideHiddenResults => _settings.IsHideHiddenResults;
        public bool IsHideResultOmissions => _settings.IsHideResultOmissions;

        // The SDK and launcher must both parse the attribute clause with global regex and whole-word mode off.
        private bool UseInlineRegex => IsHideHiddenResults && _settings.IsRegExEnabled;

        private bool _useSettingsSortKey;
        private bool _useSettingsSortDirection;
        private bool _isSettingSort;

        private Filter _currentFilter;
        public Filter Filter
        {
            get => _currentFilter;
            set
            {
                if (EqualityComparer<Filter>.Default.Equals(_currentFilter, value))
                    return;

                // Cleared before the change is announced, so the search that follows uses the filter's sort.
                _useSettingsSortKey = false;
                _useSettingsSortDirection = false;
                SetProperty(ref _currentFilter, value);
                _settings.LastFilter = value.Name;
            }
        }

        private readonly SearchHistory _history;
        private readonly FilterProvider _filterProvider;
        private readonly ISettings _settings;
        private readonly IEverythingClient _everythingClient;

        public SearchState(
            SearchHistory history,
            FilterProvider filterProvider,
            ISettings settings,
            IEverythingClient everythingClient
        )
        {
            _history = history;
            _filterProvider = filterProvider;
            _settings = settings;
            _everythingClient = everythingClient;

            _currentFilter = _filterProvider.GetInitialFilter();

            _settings.PropertyChanged += OnSettingsChanged;
        }

        public void Reset()
        {
            if (_settings.IsEnableHistory)
                _history.AddToHistory(SearchTerm);
            else
                SearchTerm = "";

            Filter = _filterProvider.GetInitialFilter();
        }

        public string GetPreviousSearchTerm() => _history.GetPreviousItem();

        public string GetNextSearchTerm() => _history.GetNextItem();

        public void ClearHistory() => _history.ClearHistory();

        public void CycleFilters(int offset = 1)
        {
            var filterCount = _filterProvider.Filters.Count;
            if (filterCount == 0)
                return;

            var currentIndex = _filterProvider.Filters.IndexOf(Filter);
            var newIndex = (currentIndex + offset + filterCount) % filterCount;
            Filter = _filterProvider.Filters[newIndex];
        }

        public void SelectFilterFromIndex(int index)
        {
            if (index < 0 || index >= _filterProvider.Filters.Count)
                return;

            Filter = _filterProvider.Filters[index];
        }

        public bool CanSortBy(SortBy sortBy, bool descending) =>
            _everythingClient.GetIsFastSort(sortBy, descending) || sortBy is SortBy.TypeName or SortBy.FileListFilename;

        // Overrides the filter's sort and notifies listeners once after both settings are updated.
        public void SetSort(SortBy? sortBy = null, bool? descending = null)
        {
            _isSettingSort = true;
            try
            {
                if (sortBy is { } key)
                {
                    _useSettingsSortKey = true;
                    _settings.SortBy = (int)key;
                }

                if (descending is { } isDescending)
                {
                    _useSettingsSortDirection = true;
                    _settings.IsSortDescending = isDescending;
                }
            }
            finally
            {
                _isSettingSort = false;
            }

            OnPropertyChanged(sortBy is not null ? nameof(EffectiveSortBy) : nameof(EffectiveIsSortDescending));
        }

        private string ApplyMacros(string searchTerm)
        {
            var result = searchTerm;

            foreach (var f in _filterProvider.Filters)
            {
                if (string.IsNullOrEmpty(f.Macro))
                    continue;

                result = result.Replace(f.Macro + ":", f.Search + " ");
            }

            var defaultMacros = new Dictionary<string, string>
            {
                // Macros quot:, gt: and lt: are not supported by the SDK
                { "apos:", "'" },
                { "amp:", "&" },
            };
            foreach (var defaultMacro in defaultMacros)
            {
                result = result.Replace(defaultMacro.Key, defaultMacro.Value);
            }

            return result;
        }

        public string BuildSearchTerm()
        {
            var supportsEverything15 = _everythingClient.GetEverythingVersion().Minor >= 5;
            // The filter prefix comes first so the filter's own match settings aren't overridden by
            // the global modifiers below. Its search text starts from Everything's defaults, hence
            // the false values.
            var filterPrefix = Filter.GetSearchPrefix(
                IsMatchCase,
                IsMatchWholeWord,
                IsMatchPath,
                IsRegExEnabled,
                false,
                false,
                false,
                false,
                false,
                supportsEverything15
            );
            if (!IsHideHiddenResults)
                return ApplyMacros(filterPrefix + ApplyGlobalModifiers(SearchTerm, supportsEverything15));

            // Group each expanded operand independently so an OR cannot bypass either constraint.
            var query = "";
            if (filterPrefix.Length > 0)
            {
                // Complete the filter before the closing bracket added by GetSearchPrefix.
                var filter = ApplyMacros(Filter.Search);
                if (Filter.IsRegExEnabled)
                    filter = filterPrefix.Replace($"<{Filter.Search}>", QuoteRegex(filter));
                else
                {
                    filter = CompleteOperand(filter);
                    if (filterPrefix != $"{Filter.Search} ")
                        filter = filterPrefix.Replace($"<{Filter.Search}>", $"<{filter}>");
                }

                if (!string.IsNullOrWhiteSpace(filter))
                    query = $"<{filter.Trim()}> ";
            }

            var term = ApplyMacros(SearchTerm);
            if (UseInlineRegex)
            {
                if (term.Length > 0)
                    query += $"regex:{QuoteRegex(term)} ";
            }
            else
            {
                term = ApplyGlobalModifiers(CompleteOperand(term), supportsEverything15);
                if (!string.IsNullOrWhiteSpace(term))
                    query += $"<{term}> ";
            }

            return query + "!attrib:H";
        }

        // While typing, keep quotes and groups inside the operand so they cannot consume !attrib:H.
        private static string CompleteOperand(string term)
        {
            var quoted = false;
            var missingOpen = 0;
            var missingClose = 0;
            for (var i = 0; i < term.Length; i++)
            {
                var c = term[i];
                if (c == '"')
                    quoted = !quoted;
                else if (!quoted && (c is '<' or '>') && !IsComparison(term, i))
                {
                    if (c == '<')
                        missingClose++;
                    else if (missingClose > 0)
                        missingClose--;
                    else
                        missingOpen++;
                }
            }

            if (!quoted && missingOpen == 0 && missingClose == 0)
                return term;

            return new string('<', missingOpen) + term + (quoted ? "\"" : "") + new string('>', missingClose);
        }

        private static bool IsComparison(string term, int index)
        {
            // In expressions such as size:<4 and dm:<today the bracket is an operator.
            if (index == 0 || term[index - 1] != ':')
                return false;

            var start = index - 1;
            while (start > 0 && char.IsAsciiLetter(term[start - 1]))
                start--;

            return term[start..(index - 1)].ToLowerInvariant() switch
            {
                "size" or "len" or "depth" or "childcount" or "childfilecount" or "childfoldercount" => true,
                "dm" or "dc" or "da" or "dr" or "datemodified" or "datecreated" or "dateaccessed" or "daterun" => true,
                "rc" or "runcount" => true,
                _ => false,
            };
        }

        private static string QuoteRegex(string pattern)
        {
            // Everything strips quotes. Encode both " and \" as hex, leaving other escape pairs intact.
            if (pattern.Contains('"'))
                pattern = Regex.Replace(pattern, @"\\.|""", m => m.Value.EndsWith('"') ? @"\x22" : m.Value);

            return $"\"{pattern}\"";
        }

        private string ApplyGlobalModifiers(string term, bool supportsEverything15)
        {
            if (_settings.IsRegExEnabled)
                return term;

            var modifiers = "";

            if (IsMatchDiacritics)
                modifiers += "diacritics:";

            if (supportsEverything15)
            {
                if (IsMatchPrefix)
                    modifiers += "prefix:";
                if (IsMatchSuffix)
                    modifiers += "suffix:";
                if (IsIgnorePunctuation)
                    modifiers += "ignore-punctuation:";
                if (IsIgnoreWhitespace)
                    modifiers += "ignore-whitespace:";
            }

            if (string.IsNullOrEmpty(modifiers) || string.IsNullOrEmpty(term))
                return term;

            return $"{modifiers}<{term}>";
        }

        public SearchQuery BuildSearchQuery()
        {
            return new SearchQuery(
                BuildSearchTerm(),
                EffectiveSortBy,
                EffectiveIsSortDescending,
                IsMatchCase,
                IsMatchPath,
                IsMatchWholeWord,
                IsRegExEnabled,
                IsHideResultOmissions
            );
        }

        private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(ISettings.IsMatchCase):
                    OnPropertyChanged(nameof(IsMatchCase));
                    break;
                case nameof(ISettings.IsMatchPath):
                    OnPropertyChanged(nameof(IsMatchPath));
                    break;
                case nameof(ISettings.IsMatchWholeWord):
                    OnPropertyChanged(nameof(IsMatchWholeWord));
                    break;
                case nameof(ISettings.IsMatchDiacritics):
                    OnPropertyChanged(nameof(IsMatchDiacritics));
                    break;
                case nameof(ISettings.IsMatchPrefix):
                    OnPropertyChanged(nameof(IsMatchPrefix));
                    break;
                case nameof(ISettings.IsMatchSuffix):
                    OnPropertyChanged(nameof(IsMatchSuffix));
                    break;
                case nameof(ISettings.IsIgnorePunctuation):
                    OnPropertyChanged(nameof(IsIgnorePunctuation));
                    break;
                case nameof(ISettings.IsIgnoreWhitespace):
                    OnPropertyChanged(nameof(IsIgnoreWhitespace));
                    break;
                case nameof(ISettings.IsRegExEnabled):
                    OnPropertyChanged(nameof(IsRegExEnabled));
                    break;
                case nameof(ISettings.IsHideResultOmissions):
                    OnPropertyChanged(nameof(IsHideResultOmissions));
                    break;
                case nameof(ISettings.IsHideHiddenResults):
                    OnPropertyChanged(nameof(IsHideHiddenResults));
                    break;
                case nameof(ISettings.SortBy) when !_isSettingSort:
                    OnPropertyChanged(nameof(SortBy));
                    break;
                case nameof(ISettings.IsSortDescending) when !_isSettingSort:
                    OnPropertyChanged(nameof(IsSortDescending));
                    break;
                case nameof(ISettings.IsHideEmptySearchResults):
                    SearchTerm = "";
                    OnPropertyChanged(nameof(SearchTerm));
                    break;
            }
        }
    }
}
