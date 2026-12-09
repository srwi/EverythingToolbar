using System;
using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    public sealed partial class SearchSession : ObservableObject, IDisposable
    {
        private const int PageSize = 256;

        private readonly SearchState _searchState;
        private readonly IEverythingClient _everythingClient;
        private readonly ISettings _settings;
        private readonly IWindowsSettingsCatalog _windowsSettings;
        private readonly IFilterNames _filterNames;

        private VirtualizingCollection<SearchResult>? _collection;
        private bool _started;

        public SearchSession(
            SearchState searchState,
            IEverythingClient everythingClient,
            ISettings settings,
            IWindowsSettingsCatalog windowsSettings,
            IFilterNames filterNames
        )
        {
            _searchState = searchState;
            _everythingClient = everythingClient;
            _settings = settings;
            _windowsSettings = windowsSettings;
            _filterNames = filterNames;

            _searchState.PropertyChanged += OnSearchStateChanged;
        }

        public IList? Results => _collection;

        public int TotalCount { get; private set; }

        public bool IsBusy => _collection is { IsBusy: true };

        public bool IsWindowsSettingsSearch { get; private set; }

        public event Action? ResultsReset;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(SelectedResult))]
        private int _selectedIndex = -1;

        public SearchResult? SelectedResult =>
            _collection != null && SelectedIndex >= 0 && SelectedIndex < _collection.Count
                ? _collection[SelectedIndex]
                : null;

        public int VisiblePageCount { get; set; } = 1;

        public bool KeepSearchBoxFocused => _settings.IsAutoSelectFirstResult;

        public void AutoSelect()
        {
            var targetIndex = _settings.IsAutoSelectFirstResult && TotalCount > 0 ? 0 : -1;
            if (SelectedIndex == targetIndex && targetIndex == 0)
            {
                SelectedIndex = -1;
            }

            SelectedIndex = targetIndex;
        }

        public void ClearSelection() => SelectedIndex = -1;

        public void MoveDown()
        {
            if (TotalCount == 0)
                return;

            if (SelectedIndex == TotalCount - 1)
            {
                switch (_settings.ListFocusBehavior)
                {
                    case FocusBehavior.Repeat:
                        SelectedIndex = 0;
                        break;
                    case FocusBehavior.RepeatWithSearch:
                        SelectedIndex = -1;
                        break;
                }
            }
            else
            {
                SelectedIndex += 1; // from -1 â†’ 0 (select first), otherwise next
            }
        }

        public void MoveUp()
        {
            if (TotalCount == 0)
                return;

            if (SelectedIndex > 0)
            {
                SelectedIndex -= 1;
            }
            else if (SelectedIndex == 0)
            {
                switch (_settings.ListFocusBehavior)
                {
                    case FocusBehavior.Repeat:
                        SelectedIndex = TotalCount - 1; // jump to end
                        break;
                    case FocusBehavior.RepeatWithSearch:
                        SelectedIndex = -1;
                        break;
                    case FocusBehavior.Clamp:
                    default:
                        if (!_settings.IsAutoSelectFirstResult)
                            SelectedIndex = -1;
                        break;
                }
            }
            else // no selection
            {
                if (_settings.ListFocusBehavior != FocusBehavior.Clamp)
                    SelectedIndex = TotalCount - 1; // jump to end
            }
        }

        public void SelectFirst()
        {
            if (TotalCount > 0)
                SelectedIndex = 0;
        }

        public void SelectLast()
        {
            if (TotalCount > 0)
                SelectedIndex = TotalCount - 1;
        }

        public void PageDown() => SelectByOffset(VisiblePageCount);

        public void PageUp() => SelectByOffset(-VisiblePageCount);

        private void SelectByOffset(int offset)
        {
            if (TotalCount == 0)
                return;

            SelectedIndex = Math.Clamp(SelectedIndex + offset, 0, TotalCount - 1);
        }

        public bool IsAsync
        {
            set
            {
                if (_collection != null)
                    _collection.IsAsync = value;
            }
        }

        public void Start()
        {
            _started = true;
            Rebuild();
        }

        private void Rebuild()
        {
            if (!_started)
                return;

            var settingsTerm = _searchState.WindowsSettingsSearchTerm;
            var isWindowsSettingsSearch = settingsTerm != null;
            if (IsWindowsSettingsSearch != isWindowsSettingsSearch)
            {
                IsWindowsSettingsSearch = isWindowsSettingsSearch;
                ReleaseCollection();
                TotalCount = 0;
                ClearSelection();
                OnPropertyChanged(nameof(IsWindowsSettingsSearch));
                OnPropertyChanged(nameof(TotalCount));
                OnPropertyChanged(nameof(IsBusy));
            }

            if (_settings.IsHideEmptySearchResults && string.IsNullOrEmpty(_searchState.SearchTerm))
            {
                ReleaseCollection();
                TotalCount = 0;
                ClearSelection();
                OnPropertyChanged(nameof(Results));
                OnPropertyChanged(nameof(TotalCount));
                OnPropertyChanged(nameof(IsBusy));
                return;
            }

            IItemsProvider<SearchResult> newProvider = settingsTerm != null
                ? new WindowsSettingsItemsProvider(_windowsSettings, settingsTerm, _filterNames.WindowsSettings)
                : new EverythingItemsProvider(_everythingClient, _searchState.BuildSearchQuery());

            if (_collection == null)
            {
                _collection = new VirtualizingCollection<SearchResult>(newProvider, PageSize);
                _collection.CollectionChanged += OnCollectionChanged;
                _collection.PropertyChanged += OnCollectionPropertyChanged;
                if (_collection.Count > 0)
                    OnCollectionChanged(_collection, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
            }
            else
            {
                _collection.UpdateProvider(newProvider);
            }

            OnPropertyChanged(nameof(Results));
        }

        private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Replace)
            {
                if (e.NewStartingIndex == SelectedIndex)
                    OnPropertyChanged(nameof(SelectedResult));
                return;
            }

            if (e.Action != NotifyCollectionChangedAction.Reset)
                return;

            TotalCount = _collection?.Count ?? 0;
            OnPropertyChanged(nameof(TotalCount));
            OnPropertyChanged(nameof(SelectedResult));
            ResultsReset?.Invoke();
        }

        private void OnCollectionPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(VirtualizingCollection<SearchResult>.IsBusy))
                OnPropertyChanged(nameof(IsBusy));
        }

        private void OnSearchStateChanged(object? sender, PropertyChangedEventArgs e) => Rebuild();

        private void ReleaseCollection()
        {
            if (_collection == null)
                return;

            _collection.CollectionChanged -= OnCollectionChanged;
            _collection.PropertyChanged -= OnCollectionPropertyChanged;
            _collection.Dispose();
            _collection = null;
        }

        public void Dispose()
        {
            ReleaseCollection();
            _searchState.PropertyChanged -= OnSearchStateChanged;
        }
    }
}
