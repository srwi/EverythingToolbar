using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    public sealed class EverythingItemsProvider : IItemsProvider<SearchResultItem>
    {
        private readonly IEverythingClient _client;
        private readonly SearchQuery _query;

        private int _inFlightCount;
        public bool IsBusy => Volatile.Read(ref _inFlightCount) > 0;

        public event PropertyChangedEventHandler? PropertyChanged;

        public EverythingItemsProvider(IEverythingClient client, SearchQuery query)
        {
            _client = client;
            _query = query;
        }

        public Task<int> FetchCount(int pageSize, bool isAsync, CancellationToken cancellationToken)
        {
            // The token cannot interrupt a query already in flight, but it does stop a superseded
            // one from ever starting.
            if (!isAsync)
                return Task.FromResult(_client.QueryCountSync(_query, pageSize, cancellationToken));

            return TrackBusyState(_client.QueryCountAsync(_query, pageSize, cancellationToken));
        }

        public async Task<IReadOnlyList<SearchResultItem>> FetchRange(
            int startIndex,
            int pageSize,
            bool isAsync,
            CancellationToken cancellationToken
        )
        {
            IReadOnlyList<SearchResult> data;
            if (!isAsync)
                data = _client.QueryRangeSync(_query, startIndex, pageSize, cancellationToken);
            else
                data = await TrackBusyState(_client.QueryRangeAsync(_query, startIndex, pageSize, cancellationToken));

            return data;
        }

        public bool TryFetchCachedFirstPage(out IReadOnlyList<SearchResultItem> items)
        {
            bool cached = _client.TryReadCachedFirstPage(_query, out var page);
            items = page;
            return cached;
        }

        private async Task<T> TrackBusyState<T>(Task<T> task)
        {
            if (task.IsCompleted)
                return await task;

            if (Interlocked.Increment(ref _inFlightCount) == 1)
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsBusy)));

            try
            {
                return await task;
            }
            finally
            {
                if (Interlocked.Decrement(ref _inFlightCount) == 0)
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsBusy)));
            }
        }
    }
}
