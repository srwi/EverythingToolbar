using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    internal sealed class StartMenuItemsProvider(IStartMenuCatalog catalog, ISettingsPages settings, string query)
        : IItemsProvider<SearchResultItem>
    {
        private readonly string _settingLabel = settings.SettingLabel;
        private readonly string _applicationLabel = settings.ApplicationLabel;
        private SearchResultItem[] _results = [];
        private int _pageSize;
        public bool IsBusy { get; private set; }
        public event PropertyChangedEventHandler? PropertyChanged;

        public async Task<int> FetchCount(int pageSize, bool isAsync, CancellationToken cancellationToken)
        {
            _pageSize = pageSize;
            IsBusy = true;
            PropertyChanged?.Invoke(this, new(nameof(IsBusy)));
            try
            {
                var apps = await catalog.GetApplicationsAsync().WaitAsync(cancellationToken);
                var pages = settings.Pages.ToArray();
                _results = await Task.Run(
                    () => Search(apps.Cast<LaunchTarget>().Concat(pages), query, cancellationToken),
                    cancellationToken
                );
                return _results.Length;
            }
            finally
            {
                IsBusy = false;
                PropertyChanged?.Invoke(this, new(nameof(IsBusy)));
            }
        }

        public Task<IReadOnlyList<SearchResultItem>> FetchRange(
            int startIndex,
            int pageSize,
            bool isAsync,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(GetPage(startIndex, pageSize));
        }

        public bool TryFetchCachedFirstPage(out IReadOnlyList<SearchResultItem> items)
        {
            items = GetPage(0, _pageSize);
            return true;
        }

        private IReadOnlyList<SearchResultItem> GetPage(int start, int size) =>
            start >= _results.Length
                ? Array.Empty<SearchResultItem>()
                : new ArraySegment<SearchResultItem>(_results, start, Math.Min(size, _results.Length - start));

        private SearchResultItem[] Search(IEnumerable<LaunchTarget> entries, string query, CancellationToken token)
        {
            string text = query.Trim();
            string[] words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var matches = new List<(int Rank, LaunchResult Result)>();
            foreach (LaunchTarget entry in entries)
            {
                token.ThrowIfCancellationRequested();
                if (Match(entry, text, words, out int rank) is { } result)
                    matches.Add((rank, result));
            }

            return matches
                .OrderBy(match => match.Rank)
                .ThenBy(match => match.Result.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(match => match.Result.Entry.LaunchPath, StringComparer.Ordinal)
                .Select(match => (SearchResultItem)match.Result)
                .ToArray();
        }

        private LaunchResult? Match(LaunchTarget entry, string text, string[] words, out int rank)
        {
            const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
            CompareInfo comparer = CultureInfo.CurrentCulture.CompareInfo;
            string name = entry.Name;
            string description = entry is SettingsEntry ? _settingLabel : _applicationLabel;
            rank = 0;
            if (words.Length == 0)
                return new(entry, name, description);

            bool[] marked = new bool[name.Length];
            foreach (string word in words)
            {
                int index = comparer.IndexOf(name.AsSpan(), word.AsSpan(), options, out int length);
                if (index < 0)
                {
                    if (entry is not SettingsEntry page || comparer.IndexOf(page.Keywords, word, options) < 0)
                        return null;
                    rank = 4;
                    continue;
                }

                Array.Fill(marked, true, index, length);
                rank = Math.Max(
                    rank,
                    index == 0 ? 1
                        : char.IsLetterOrDigit(name[index - 1]) ? 3
                        : 2
                );
            }
            if (comparer.Compare(name, text, options) == 0)
                rank = 0;
            else if (comparer.IsPrefix(name, text, options))
                rank = 1;

            var title = new StringBuilder();
            bool highlighting = false;
            for (int i = 0; i < name.Length; i++)
            {
                if (marked[i] != highlighting)
                    title.Append('*');
                highlighting = marked[i];
                title.Append(name[i]);
            }
            if (highlighting)
                title.Append('*');
            return new(entry, title.ToString(), description);
        }
    }
}
