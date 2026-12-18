using System.Collections.Generic;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using EverythingToolbar.Core.Data;

namespace EverythingToolbar.App.Search
{
    public sealed partial class SearchState : ObservableObject
    {
        [ObservableProperty]
        private string _searchTerm = "";

        private readonly SearchProviderRegistry _providers;
        public ISearchProvider Provider => _providers[Filter.Source];
        public bool CanSort => Provider.Descriptor.Sorting != null;
        public SortOrder? Sort => Provider.Descriptor.Sorting?.Current(Filter);

        private bool _isSettingSort;
        private Filter _currentFilter;
        public Filter Filter
        {
            get => _currentFilter;
            set
            {
                if (EqualityComparer<Filter>.Default.Equals(_currentFilter, value))
                    return;

                Provider.Descriptor.Sorting?.ResetOverrides();
                SetProperty(ref _currentFilter, value);
                OnPropertyChanged(nameof(CanSort));
                _settings.WasStartMenuSelected = value.IsStartMenu;
                if (value.UsesEverything)
                    _settings.LastFilter = value.Name;
            }
        }

        private readonly SearchHistory _history;
        private readonly FilterProvider _filterProvider;
        private readonly ISettings _settings;

        public SearchState(
            SearchHistory history,
            FilterProvider filterProvider,
            ISettings settings,
            SearchProviderRegistry providers
        )
        {
            _providers = providers;
            _history = history;
            _filterProvider = filterProvider;
            _settings = settings;

            _currentFilter = _filterProvider.GetInitialFilter();

            _settings.PropertyChanged += OnSettingsChanged;
        }

        public void Reset()
        {
            if (_settings.IsEnableHistory)
                _history.AddToHistory(SearchTerm);
            else
                SearchTerm = "";

            Filter initialFilter = _filterProvider.GetInitialFilter();
            if (!EqualityComparer<Filter>.Default.Equals(_currentFilter, initialFilter))
            {
                Filter = initialFilter;
            }
            else if (Provider.Descriptor.Sorting is { } sorting)
            {
                SortOrder? previousSort = Sort;
                sorting.ResetOverrides();
                if (!Equals(previousSort, Sort))
                    OnPropertyChanged(nameof(Sort));
            }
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

        public bool TrySetSort(SortOption? option = null, bool? descending = null)
        {
            if (Provider.Descriptor.Sorting is not { } sorting)
                return false;

            // Both settings can change together. Rebuild only after the complete order is stored.
            _isSettingSort = true;
            try
            {
                if (!sorting.TrySet(Filter, option, descending))
                    return false;
            }
            finally
            {
                _isSettingSort = false;
            }

            OnPropertyChanged(nameof(Sort));
            return true;
        }

        private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(ISettings.IsStartMenuFilterEnabled):
                    if (!_settings.IsStartMenuFilterEnabled && Filter.IsStartMenu)
                        Filter = _filterProvider.GetInitialFilter();
                    break;
                case string key when !_isSettingSort && Provider.Descriptor.Sorting?.IsSortSetting(key) == true:
                    OnPropertyChanged(nameof(Sort));
                    break;
                case nameof(ISettings.IsHideEmptySearchResults):
                    if (SearchTerm.Length == 0)
                        OnPropertyChanged(nameof(SearchTerm));
                    else
                        SearchTerm = "";
                    break;
            }
        }
    }
}
