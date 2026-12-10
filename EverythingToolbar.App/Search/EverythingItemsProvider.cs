using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    public sealed class EverythingItemsProvider : IItemsProvider<SearchResult>
    {
        private readonly IEverythingClient _client;
        private readonly SearchQuery _query;
        private readonly IApplicationNames? _applicationNames;
        private readonly string? _applicationSearchTerm;
        private readonly bool _matchDiacritics;
        private Task<SearchQuery>? _preparedQuery;
        private IList<SearchResult>? _firstPage;

        private bool _isBusy;
        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (_isBusy != value)
                {
                    _isBusy = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsBusy)));
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public EverythingItemsProvider(
            IEverythingClient client,
            SearchQuery query,
            IApplicationNames? applicationNames,
            string? applicationSearchTerm,
            bool matchDiacritics
        )
        {
            _client = client;
            _query = query;
            _applicationNames = applicationNames;
            _applicationSearchTerm = applicationSearchTerm;
            _matchDiacritics = matchDiacritics;
        }

        public Task<int> FetchCount(int pageSize, bool isAsync, CancellationToken cancellationToken)
        {
            // The token cannot interrupt a query already in flight, but it does stop a superseded
            // one from ever starting.
            if (!isAsync)
                return Task.FromResult(_client.QueryCountSync(_query, pageSize, cancellationToken));

            return TrackBusyState(FetchCountAsync(pageSize, cancellationToken));
        }

        private async Task<int> FetchCountAsync(int pageSize, CancellationToken cancellationToken)
        {
            var query = await GetPreparedQuery(cancellationToken);
            var count = await _client.QueryCountAsync(query, pageSize, cancellationToken);
            if (_applicationNames != null && count > 0 && _client.TryReadCachedFirstPage(query, out var results))
                _firstPage = await ApplyNamesAsync(_applicationNames, results, cancellationToken);

            return count;
        }

        public Task<IList<SearchResult>> FetchRange(
            int startIndex,
            int pageSize,
            bool isAsync,
            CancellationToken cancellationToken
        )
        {
            if (!isAsync)
                return Task.FromResult(_client.QueryRangeSync(_query, startIndex, pageSize, cancellationToken));

            return TrackBusyState(FetchRangeAsync(startIndex, pageSize, cancellationToken));
        }

        private async Task<IList<SearchResult>> FetchRangeAsync(
            int startIndex,
            int pageSize,
            CancellationToken cancellationToken
        )
        {
            var query = await GetPreparedQuery(cancellationToken);
            var results = await _client.QueryRangeAsync(query, startIndex, pageSize, cancellationToken);
            return _applicationNames == null || results.Count == 0
                ? results
                : await ApplyNamesAsync(_applicationNames, results, cancellationToken);
        }

        private static Task<IList<SearchResult>> ApplyNamesAsync(
            IApplicationNames names,
            IList<SearchResult> results,
            CancellationToken cancellationToken
        ) => Task.Run<IList<SearchResult>>(() =>
            {
                var namedResults = new List<SearchResult>(results.Count);
                foreach (var result in results)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var name = names.GetDisplayName(result);
                    namedResults.Add(name == null ? result : result with { ApplicationName = name });
                }

                return namedResults;
            }, cancellationToken);

        public bool TryFetchCachedFirstPage(out IList<SearchResult> items)
        {
            if (_applicationNames == null)
                return _client.TryReadCachedFirstPage(_query, out items);

            items = _firstPage ?? [];
            return _firstPage != null;
        }

        private Task<SearchQuery> GetPreparedQuery(CancellationToken cancellationToken) =>
            _applicationNames == null || _applicationSearchTerm == null
                ? Task.FromResult(_query)
                : _preparedQuery ??= ApplicationSearch.PrepareQueryAsync(
                    _client, _applicationNames, _query, _applicationSearchTerm, _matchDiacritics, cancellationToken
                );

        private async Task<T> TrackBusyState<T>(Task<T> task)
        {
            if (task.IsCompleted)
                return await task;

            IsBusy = true;
            try
            {
                return await task;
            }
            finally
            {
                IsBusy = false;
            }
        }
    }
}
