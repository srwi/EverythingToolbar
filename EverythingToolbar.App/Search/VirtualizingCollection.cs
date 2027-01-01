using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using EverythingToolbar.App.Helpers;
using EverythingToolbar.Core.Search;
using NLog;

namespace EverythingToolbar.App.Search
{
    public sealed partial class VirtualizingCollection<T>
        : ObservableObject,
            IList<T>,
            IList,
            INotifyCollectionChanged,
            IDisposable
    {
        private static readonly ILogger Logger = ToolbarLogger.GetLogger(
            "EverythingToolbar.App.Search.VirtualizingCollection"
        );

        public VirtualizingCollection(IItemsProvider<T> itemsProvider, int pageSize)
        {
            PageSize = pageSize;

            ItemsProvider = itemsProvider;
            ItemsProvider.PropertyChanged += OnItemsProviderPropertyChanged;

            LoadCount();
        }

        // Canceled when the provider is replaced or the collection disposed, so abandoned fetches can't deliver stale results.
        private CancellationTokenSource _cancellationTokenSource = new();

        private int PageSize { get; }

        private int _count;
        public int Count
        {
            get => _count;
            private set
            {
                _count = value;

                // Drop placeholders beyond the new count; a page load will never replace them.
                if (_displayedItems.Count > 0)
                {
                    var staleIndices = _displayedItems.Keys.Where(index => index >= _count).ToList();
                    foreach (var index in staleIndices)
                        _displayedItems.Remove(index);
                }

                OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
                OnPropertyChanged(nameof(Count));
            }
        }

        [ObservableProperty]
        private bool _isAsync = true;

        private IItemsProvider<T> ItemsProvider { get; set; }

        public bool IsBusy => ItemsProvider.IsBusy;

        public void UpdateProvider(IItemsProvider<T> newProvider)
        {
            if (ItemsProvider == newProvider)
                return;

            _cancellationTokenSource.Cancel();
            _cancellationTokenSource.Dispose();
            _cancellationTokenSource = new CancellationTokenSource();

            _pages = new Dictionary<int, List<T>?>();
            _retainedSelection.Clear();
            _pendingPages.Clear();
            _pageAccessOrder.Clear();
            _pageAccessNodes.Clear();

            ItemsProvider.PropertyChanged -= OnItemsProviderPropertyChanged;
            ItemsProvider = newProvider;
            ItemsProvider.PropertyChanged += OnItemsProviderPropertyChanged;

            LoadCount();
        }

        public void Dispose()
        {
            _cancellationTokenSource.Cancel();
            _cancellationTokenSource.Dispose();
        }

        private void OnItemsProviderPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(IsBusy))
            {
                OnPropertyChanged(nameof(IsBusy));
            }
        }

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        private void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
        {
            CollectionChanged?.Invoke(this, e);
        }

        private async void LoadCount()
        {
            var cancellationToken = _cancellationTokenSource.Token;

            if (IsAsync)
            {
                try
                {
                    int count = await ItemsProvider.FetchCount(PageSize, isAsync: true, cancellationToken);
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        PrefetchFirstPage(count);
                        Count = count;
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception e)
                {
                    Logger.Debug(e, "Failed to load the result count.");
                }
            }
            else
            {
                Count = ItemsProvider.FetchCount(PageSize, isAsync: false, cancellationToken).GetAwaiter().GetResult();
            }
        }

        // The count reply leaves the first page in the provider's reach, so caching it before Count raises Reset lets
        // the ListView bind real data on its first pass. Otherwise every visible row binds twice per query: once
        // against the previous query's rows, once against the Replace notifications from LoadPageAsync.
        private void PrefetchFirstPage(int count)
        {
            if (count <= 0 || _pages.ContainsKey(0))
                return;

            if (!ItemsProvider.TryFetchCachedFirstPage(out var items))
                return;

            _pages[0] = items as List<T> ?? items.ToList();
            TouchPage(0);
        }

        private List<T> LoadPage(int index)
        {
            var items = ItemsProvider
                .FetchRange(index * PageSize, PageSize, isAsync: false, _cancellationTokenSource.Token)
                .GetAwaiter()
                .GetResult();
            var page = new List<T>(items);
            return page;
        }

        private readonly Dictionary<int, Task> _pendingPages = new();

        internal async Task<IReadOnlyList<T>> GetRangeAsync(int start, int count)
        {
            var token = _cancellationTokenSource.Token;
            List<T> results = new(count);
            while (results.Count < count)
            {
                int index = start + results.Count;
                int pageIndex = index / PageSize;
                int offset = index % PageSize;
                int length = Math.Min(PageSize - offset, count - results.Count);
                _ = GetItemAtIndex(index);
                if (_pendingPages.TryGetValue(pageIndex, out Task? pending))
                    await pending;

                if (
                    token.IsCancellationRequested
                    || !_pages.TryGetValue(pageIndex, out var page)
                    || page == null
                    || page.Count < offset + length
                )
                    return [];

                results.AddRange(page.GetRange(offset, length));
            }
            return results;
        }

        private async Task LoadPageAsync(int index)
        {
            var cancellationToken = _cancellationTokenSource.Token;

            // The provider can answer page 0 synchronously from the SDK's leftover result list. Without this
            // yield the Replace notifications below would fire from inside the indexer, i.e. while WPF is
            // realizing containers.
            await Task.Yield();

            try
            {
                var items = await ItemsProvider.FetchRange(
                    index * PageSize,
                    PageSize,
                    isAsync: true,
                    cancellationToken
                );

                if (cancellationToken.IsCancellationRequested)
                    return;

                List<T>? newItems = items as List<T> ?? items?.ToList();
                _pages[index] = newItems;
                TouchPage(index);
                TrimPages();

                try
                {
                    for (int i = 0; i < newItems?.Count; i++)
                    {
                        var itemIndex = index * PageSize + i;

                        if (_displayedItems.TryGetValue(itemIndex, out var oldItem))
                        {
                            // Keep in sync so a later Replace reports the correct oldItem.
                            _displayedItems[itemIndex] = newItems[i];

                            OnCollectionChanged(
                                new NotifyCollectionChangedEventArgs(
                                    NotifyCollectionChangedAction.Replace,
                                    newItems[i],
                                    oldItem,
                                    itemIndex
                                )
                            );
                        }
                    }
                }
                catch (Exception e)
                {
                    Logger.Debug(e, "Failed to notify page {0} item replacements; falling back to a reset.", index);
                    OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
                }
            }
            catch (OperationCanceledException)
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                _pages.Remove(index); // Page needs to be loaded again in the future
                RemovePageTracking(index);
            }
            catch (Exception e)
            {
                Logger.Debug(e, "Failed to load page {0}.", index);

                if (cancellationToken.IsCancellationRequested)
                    return;

                // Clear the loading marker so the next access retries.
                if (_pages.TryGetValue(index, out List<T>? page) && page == null)
                {
                    _pages.Remove(index);
                    RemovePageTracking(index);
                }
            }
            finally
            {
                if (!cancellationToken.IsCancellationRequested)
                    _pendingPages.Remove(index);
            }
        }

        // Keep only selected rows addressable when their pages leave the cache.
        // WPF resolves both the existing and the new items when extending a selection.
        private readonly Dictionary<int, T> _retainedSelection = new();

        internal void RetainSelection(IReadOnlyList<T> items)
        {
            if (items.Count == 0)
            {
                _retainedSelection.Clear();
                return;
            }

            HashSet<T> added = new(items);
            foreach (var (index, item) in _retainedSelection)
            {
                if (!added.Remove(item))
                    _retainedSelection.Remove(index);
            }

            foreach (T item in added)
            {
                int index = IndexOf(item);
                if (index >= 0)
                    _retainedSelection[index] = item;
            }
        }

        public T this[int index]
        {
            get
            {
                if (_retainedSelection.TryGetValue(index, out T? selected))
                    return selected;

                // WPF scans the indexer to resolve a batch selection. Only the requested
                // range is needed, so don't load or retain placeholders for intervening pages.
                if (CachedItemsOnly)
                {
                    if (
                        _pages.TryGetValue(index / PageSize, out var page)
                        && page != null
                        && index % PageSize < page.Count
                    )
                        return page[index % PageSize];
                    return default!;
                }

                var item = GetItemAtIndex(index);

                _displayedItems[index] = item;
                return item;
            }
            set => throw new NotSupportedException();
        }

        internal bool CachedItemsOnly { get; set; }

        private T GetItemAtIndex(int index)
        {
            var pageIndex = index / PageSize;
            var pageOffset = index % PageSize;

            if (_pages.TryGetValue(pageIndex, out var page))
            {
                TouchPage(pageIndex);
                if (page != null && pageOffset < page.Count)
                {
                    return page[pageOffset];
                }

                if (_displayedItems.TryGetValue(index, out var displayedItem))
                {
                    return displayedItem;
                }

                return default!;
            }

            if (IsAsync)
            {
                _pages[pageIndex] = null; // Mark page as loading
                TouchPage(pageIndex);
                TrimPages();

                _pendingPages[pageIndex] = LoadPageAsync(pageIndex);

                if (_displayedItems.TryGetValue(index, out var displayedItem))
                    return displayedItem;

                return default!;
            }
            else
            {
                var loadedPage = LoadPage(pageIndex);
                _pages[pageIndex] = loadedPage;
                TouchPage(pageIndex);
                TrimPages();
                if (pageOffset < loadedPage.Count)
                {
                    return loadedPage[pageOffset];
                }

                return default!;
            }
        }

        private void TouchPage(int pageIndex)
        {
            if (_pageAccessNodes.TryGetValue(pageIndex, out var node))
            {
                _pageAccessOrder.Remove(node);
                _pageAccessOrder.AddFirst(node);
            }
            else
            {
                _pageAccessNodes[pageIndex] = _pageAccessOrder.AddFirst(pageIndex);
            }
        }

        private void RemovePageTracking(int pageIndex)
        {
            if (_pageAccessNodes.TryGetValue(pageIndex, out var node))
            {
                _pageAccessOrder.Remove(node);
                _pageAccessNodes.Remove(pageIndex);
            }
        }

        private void TrimPages()
        {
            while (_pages.Count > MaxResidentPages && _pageAccessOrder.Last != null)
            {
                var lruPageIndex = _pageAccessOrder.Last.Value;
                _pageAccessOrder.RemoveLast();
                _pageAccessNodes.Remove(lruPageIndex);
                _pages.Remove(lruPageIndex);

                // Drop placeholder references for the evicted page so they can be collected too
                var firstItemIndex = lruPageIndex * PageSize;
                for (var offset = 0; offset < PageSize; offset++)
                    _displayedItems.Remove(firstItemIndex + offset);
            }
        }

        object? IList.this[int index]
        {
            get => this[index];
            set => throw new NotSupportedException();
        }

        public IEnumerator<T> GetEnumerator()
        {
            return Enumerable.Empty<T>().GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        public void Add(T item)
        {
            throw new NotSupportedException();
        }

        int IList.Add(object? value)
        {
            throw new NotSupportedException();
        }

        bool IList.Contains(object? value)
        {
            return value is T typed && Contains(typed);
        }

        public bool Contains(T item)
        {
            return IndexOf(item) >= 0;
        }

        public void Clear()
        {
            throw new NotSupportedException();
        }

        int IList.IndexOf(object? value)
        {
            return value is T typed ? IndexOf(typed) : -1;
        }

        public int IndexOf(T item)
        {
            // WPF validates programmatic selections through IList. Never fetch pages for a lookup.
            foreach (var (index, selected) in _retainedSelection)
            {
                if (EqualityComparer<T>.Default.Equals(selected, item))
                    return index;
            }
            foreach (var (index, page) in _pages)
            {
                int offset = page?.IndexOf(item) ?? -1;
                if (offset >= 0)
                    return index * PageSize + offset;
            }
            return -1;
        }

        public void Insert(int index, T item)
        {
            throw new NotSupportedException();
        }

        void IList.Insert(int index, object? value)
        {
            Insert(index, (T)value!);
        }

        public void RemoveAt(int index)
        {
            throw new NotSupportedException();
        }

        void IList.Remove(object? value)
        {
            throw new NotSupportedException();
        }

        public bool Remove(T item)
        {
            throw new NotSupportedException();
        }

        public void CopyTo(T[] array, int arrayIndex)
        {
            throw new NotSupportedException();
        }

        void ICollection.CopyTo(Array array, int index)
        {
            throw new NotSupportedException();
        }

        public object SyncRoot => this;

        public bool IsSynchronized => false;

        public bool IsReadOnly => true;

        public bool IsFixedSize => false;

        private Dictionary<int, List<T>?> _pages = new();
        private readonly Dictionary<int, T> _displayedItems = new();

        private const int MaxResidentPages = 40;
        private readonly LinkedList<int> _pageAccessOrder = new(); // Most-recently-used first, least-recently-used last
        private readonly Dictionary<int, LinkedListNode<int>> _pageAccessNodes = new();
    }
}
