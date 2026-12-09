using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    internal sealed class WindowsSettingsItemsProvider : ObservableObject, IItemsProvider<SearchResult>
    {
        private readonly Task<SearchResult[]> _results;
        private int _pageSize;

        public WindowsSettingsItemsProvider(IWindowsSettingsCatalog catalog, string query, string label)
        {
            _results = FindResultsAsync(catalog, query, label);
        }

        public bool IsBusy => false;

        public async Task<int> FetchCount(int pageSize, bool isAsync, CancellationToken cancellationToken)
        {
            _pageSize = pageSize;
            return (await _results.WaitAsync(cancellationToken).ConfigureAwait(false)).Length;
        }

        public async Task<IList<SearchResult>> FetchRange(
            int startIndex,
            int pageSize,
            bool isAsync,
            CancellationToken cancellationToken
        )
        {
            var results = await _results.WaitAsync(cancellationToken).ConfigureAwait(false);
            return results.Skip(startIndex).Take(pageSize).ToArray();
        }

        public bool TryFetchCachedFirstPage(out IList<SearchResult> items)
        {
            if (_results.IsCompletedSuccessfully)
            {
                items = _results.Result.Take(_pageSize).ToArray();
                return true;
            }

            items = [];
            return false;
        }

        private static async Task<SearchResult[]> FindResultsAsync(IWindowsSettingsCatalog catalog, string query, string label)
        {
            var pages = await catalog.GetPagesAsync().ConfigureAwait(false);
            var compare = CultureInfo.CurrentCulture.CompareInfo;
            const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreSymbols;
            var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

            bool Matches(string text, string term) => compare.IndexOf(text, term, options) >= 0;

            return pages
                .Where(page => terms.All(term => Matches(page.Name, term) || Matches(page.Keywords, term)))
                .OrderByDescending(page => compare.Compare(page.Name, query, options) == 0)
                .ThenByDescending(page => compare.IsPrefix(page.Name, query, options))
                .ThenByDescending(page => terms.Count(term => Matches(page.Name, term)))
                .ThenBy(page => page.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(page => new SearchResult(label, page.Name, "", false, -1, default) { SettingsPage = page })
                .ToArray();
        }
    }
}
