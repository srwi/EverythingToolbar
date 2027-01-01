using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    public sealed partial class SearchSession : ObservableObject, IDisposable
    {
        private const int PageSize = 256;
        public const int MaxSelectionRange = PageSize;
        private readonly SearchState _searchState;
        private readonly EverythingConnection _connection;
        private readonly ISettings _settings;

        private VirtualizingCollection<SearchResult>? _collection;
        private bool _isRefreshing;
        private IReadOnlyList<SearchResult> _selectedResults = [];

        public SearchSession(SearchState searchState, EverythingConnection connection, ISettings settings)
        {
            _searchState = searchState;
            _connection = connection;
            _settings = settings;

            _connection.PropertyChanged += OnConnectionChanged;
            _searchState.PropertyChanged += OnSearchStateChanged;
        }

        public IList? Results => _collection;

        public int TotalCount { get; private set; }

        public bool IsBusy => _collection is { IsBusy: true };

        public EverythingStatus Status => _connection.Current.Status;

        public event Action<bool>? ResultsReset;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(SelectedResult))]
        [NotifyPropertyChangedFor(nameof(SelectedResults))]
        [NotifyPropertyChangedFor(nameof(SelectedCount))]
        private int _selectedIndex = -1;

        public SearchResult? SelectedResult =>
            _collection != null && SelectedIndex >= 0 && SelectedIndex < _collection.Count
                ? _collection[SelectedIndex]
                : null;

        public IReadOnlyList<SearchResult> SelectedResults =>
            _selectedResults.Count > 0 ? _selectedResults
            : SelectedResult is { } single && !string.IsNullOrEmpty(single.FullPathAndFileName) ? [single]
            : [];

        public int SelectedCount => SelectedResults.Count;

        public bool WithCachedResults(Func<bool> applySelection)
        {
            if (_collection is not { } collection)
                return false;

            collection.CachedItemsOnly = true;
            try
            {
                return applySelection();
            }
            finally
            {
                collection.CachedItemsOnly = false;
            }
        }

        public Task<IReadOnlyList<SearchResult>> GetSelectionRangeAsync(int start, int count)
        {
            if (_collection == null || start < 0 || count is <= 0 or > MaxSelectionRange || start > TotalCount - count)
                return Task.FromResult<IReadOnlyList<SearchResult>>([]);

            return _collection.GetRangeAsync(start, count);
        }

        public void SetSelectedResults(IReadOnlyList<SearchResult> results)
        {
            _collection?.RetainSelection(results);
            _selectedResults = results;
            OnPropertyChanged(nameof(SelectedResults));
            OnPropertyChanged(nameof(SelectedCount));
        }

        partial void OnSelectedIndexChanged(int value)
        {
            if (value < 0 && _selectedResults.Count > 0)
            {
                _selectedResults = [];
                OnPropertyChanged(nameof(SelectedResults));
                OnPropertyChanged(nameof(SelectedCount));
            }
        }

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

        public void ClearSelection()
        {
            _selectedResults = [];
            SelectedIndex = -1;
            OnPropertyChanged(nameof(SelectedResults));
            OnPropertyChanged(nameof(SelectedCount));
        }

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

        public void SelectFirst() => SelectBoundary(0);

        public void SelectLast() => SelectBoundary(TotalCount - 1);

        private void SelectBoundary(int index)
        {
            if (TotalCount == 0)
                return;

            // WPF won't collapse a range if the bound index already equals the destination.
            if (SelectedIndex == index && SelectedCount > 1)
                SelectedIndex = -1;
            SelectedIndex = index;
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

        public void SetVisible(bool visible)
        {
            _connection.SetVisible(visible);
            if (visible && _collection == null && Status == EverythingStatus.Ready)
                Rebuild();
        }

        public void Refresh()
        {
            _isRefreshing = true;
            Rebuild();
        }

        public void NotifyEverythingStarting() => _connection.NotifyStarting();

        private void OnConnectionChanged(object? sender, PropertyChangedEventArgs e)
        {
            OnPropertyChanged(nameof(Status));
            if (Status == EverythingStatus.Ready)
                Rebuild();
            else
                ClearResults();
        }

        private void Rebuild()
        {
            if (_connection.Current.Client is not { } client)
            {
                if (Status == EverythingStatus.Unavailable)
                    _connection.CheckStatus();
                return;
            }

            if (_settings.IsHideEmptySearchResults && string.IsNullOrEmpty(_searchState.SearchTerm))
            {
                ClearResults();
                return;
            }

            EverythingItemsProvider newProvider = new(client, _searchState.BuildSearchQuery());

            if (_collection == null)
            {
                _collection = new VirtualizingCollection<SearchResult>(newProvider, PageSize);
                _collection.CollectionChanged += OnCollectionChanged;
                _collection.PropertyChanged += OnCollectionPropertyChanged;
            }
            else
            {
                _collection.UpdateProvider(newProvider);
            }

            OnPropertyChanged(nameof(Results));
            OnPropertyChanged(nameof(IsBusy));
        }

        private void ClearResults()
        {
            if (_collection == null && TotalCount == 0 && SelectedIndex == -1)
                return;

            ReleaseCollection();
            TotalCount = 0;
            ClearSelection();
            OnPropertyChanged(nameof(Results));
            OnPropertyChanged(nameof(TotalCount));
            OnPropertyChanged(nameof(IsBusy));
        }

        private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Replace)
            {
                if (e.NewStartingIndex == SelectedIndex)
                {
                    OnPropertyChanged(nameof(SelectedResult));
                    if (_selectedResults.Count == 0)
                    {
                        OnPropertyChanged(nameof(SelectedResults));
                        OnPropertyChanged(nameof(SelectedCount));
                    }
                }
                return;
            }

            if (e.Action != NotifyCollectionChangedAction.Reset)
                return;

            TotalCount = _collection?.Count ?? 0;
            bool isRefreshing = _isRefreshing;
            _isRefreshing = false;
            _selectedResults = [];
            OnPropertyChanged(nameof(TotalCount));
            OnPropertyChanged(nameof(SelectedResult));
            OnPropertyChanged(nameof(SelectedResults));
            OnPropertyChanged(nameof(SelectedCount));
            ResultsReset?.Invoke(isRefreshing);

            if (_connection.IsVisible && TotalCount == 0)
                _connection.CheckStatus();
        }

        private void OnCollectionPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(VirtualizingCollection<SearchResult>.IsBusy))
                OnPropertyChanged(nameof(IsBusy));
        }

        private void OnSearchStateChanged(object? sender, PropertyChangedEventArgs e)
        {
            _isRefreshing = false;
            Rebuild();
        }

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
            _connection.SetVisible(false);
            _connection.PropertyChanged -= OnConnectionChanged;
            ReleaseCollection();
            _searchState.PropertyChanged -= OnSearchStateChanged;
        }
    }
}
