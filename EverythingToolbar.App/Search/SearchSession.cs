using System;
using System.Collections;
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

        private readonly SearchState _searchState;
        private readonly IEverythingClient _everythingClient;
        private readonly ISettings _settings;

        private VirtualizingCollection<SearchResult>? _collection;
        private SearchQuery? _query;
        private bool _started;
        private bool _isRefreshing;

        public SearchSession(SearchState searchState, IEverythingClient everythingClient, ISettings settings)
        {
            _searchState = searchState;
            _everythingClient = everythingClient;
            _settings = settings;

            _searchState.PropertyChanged += OnSearchStateChanged;
        }

        public IList? Results => _collection;

        public int TotalCount { get; private set; }

        public bool IsBusy => _collection is { IsBusy: true };

        public bool CanAutoRefresh => _query is { TrackChanges: true } && _everythingClient.ResultChanges != null;

        public event Action<bool>? ResultsReset;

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

        public void Refresh()
        {
            _isRefreshing = true;
            Rebuild();
        }

        public async Task RefreshIfChangedAsync(int firstVisibleIndex)
        {
            SearchQuery? query = _query;
            if (
                query is not { TrackChanges: true }
                || _collection is not { IsAsync: true, IsBusy: false }
                || _everythingClient.ResultChanges is not { } changes
            )
                return;

            // Include the viewport cached on either side by the virtualizing panel.
            int firstPage = Math.Max(0, firstVisibleIndex - VisiblePageCount) / PageSize;
            int lastPage = (firstVisibleIndex + 2 * VisiblePageCount - 1) / PageSize;
            var update = await changes.FetchChangesAsync(
                query,
                firstPage * PageSize,
                (lastPage - firstPage + 1) * PageSize
            );

            // Even F5 replaces the query with a new, value-equal instance.
            if (update is not { } page || !ReferenceEquals(query, _query))
                return;

            // Let the usual auto-selection run when the first match appears.
            _isRefreshing = TotalCount > 0;
            _collection.RefreshPages(firstPage, page.Items, page.Count);
            _isRefreshing = false;
        }

        private void Rebuild()
        {
            if (!_started)
                return;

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

            _query = _searchState.BuildSearchQuery();
            var newProvider = new EverythingItemsProvider(_everythingClient, _query);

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
            bool isRefreshing = _isRefreshing;
            _isRefreshing = false;
            OnPropertyChanged(nameof(TotalCount));
            OnPropertyChanged(nameof(SelectedResult));
            ResultsReset?.Invoke(isRefreshing);
        }

        private void OnCollectionPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(VirtualizingCollection<SearchResult>.IsBusy))
                OnPropertyChanged(nameof(IsBusy));
            else if (
                e.PropertyName == nameof(VirtualizingCollection<SearchResult>.Count)
                && _collection != null
                && TotalCount != _collection.Count
            )
            {
                TotalCount = _collection.Count;
                OnPropertyChanged(nameof(TotalCount));
            }
        }

        private void OnSearchStateChanged(object? sender, PropertyChangedEventArgs e)
        {
            _isRefreshing = e.PropertyName == nameof(SearchState.IsAutoRefreshResults);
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
            _query = null;
        }

        public void Dispose()
        {
            ReleaseCollection();
            _searchState.PropertyChanged -= OnSearchStateChanged;
        }
    }
}
