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
    internal sealed class StartMenuItemsProvider(
        IStartMenuCatalog catalog,
        ISettingsPages settings,
        string query,
        bool showWindowsSettings,
        StartMenuSortBy sortBy,
        bool sortDescending
    ) : IItemsProvider<SearchResultItem>
    {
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
                Task<IReadOnlyList<ApplicationEntry>> appsTask = catalog.GetApplicationsAsync();
                Task<IReadOnlyList<SettingsEntry>> pagesTask = showWindowsSettings
                    ? settings.GetPagesAsync()
                    : Task.FromResult<IReadOnlyList<SettingsEntry>>([]);
                IReadOnlyList<ApplicationEntry> apps = await appsTask.WaitAsync(cancellationToken);
                IReadOnlyList<SettingsEntry> pages = await pagesTask.WaitAsync(cancellationToken);
                _results = await Task.Run(
                    () =>
                        Search(
                            apps.Cast<LaunchTarget>().Concat(pages),
                            query,
                            sortBy,
                            sortDescending,
                            cancellationToken
                        ),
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

        private static SearchResultItem[] Search(
            IEnumerable<LaunchTarget> entries,
            string query,
            StartMenuSortBy sortBy,
            bool sortDescending,
            CancellationToken token
        )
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

            IOrderedEnumerable<(int Rank, LaunchResult Result)> ordered = (sortBy, sortDescending) switch
            {
                (StartMenuSortBy.Name, false) => matches
                    .OrderBy(match => match.Result.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(match => match.Rank),
                (StartMenuSortBy.Name, true) => matches
                    .OrderByDescending(match => match.Result.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(match => match.Rank),
                (StartMenuSortBy.Type, false) => matches
                    .OrderBy(match => match.Result.Kind)
                    .ThenBy(match => match.Rank)
                    .ThenBy(match => match.Result.DisplayName, StringComparer.CurrentCultureIgnoreCase),
                (StartMenuSortBy.Type, true) => matches
                    .OrderByDescending(match => match.Result.Kind)
                    .ThenBy(match => match.Rank)
                    .ThenBy(match => match.Result.DisplayName, StringComparer.CurrentCultureIgnoreCase),
                (_, false) => matches
                    .OrderBy(match => match.Rank)
                    .ThenBy(match => match.Result.DisplayName, StringComparer.CurrentCultureIgnoreCase),
                (_, true) => matches
                    .OrderByDescending(match => match.Rank)
                    .ThenByDescending(match => match.Result.DisplayName, StringComparer.CurrentCultureIgnoreCase),
            };

            return ordered
                .ThenBy(match => match.Result.Entry.LaunchPath, StringComparer.Ordinal)
                .Select(match => (SearchResultItem)match.Result)
                .ToArray();
        }

        private static LaunchResult? Match(LaunchTarget entry, string text, string[] words, out int rank)
        {
            const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
            CompareInfo comparer = CultureInfo.CurrentCulture.CompareInfo;
            string name = entry.Name;
            rank = 0;
            if (words.Length == 0)
                return new(entry, name.Replace("*", "**"));

            bool[] marked = new bool[name.Length];
            foreach (string word in words)
            {
                int index = FindBestMatch(comparer, name, word, options, out int length, out int wordRank);
                if (index < 0)
                {
                    if (entry is not SettingsEntry page || comparer.IndexOf(page.Keywords, word, options) < 0)
                        return null;
                    rank = 4;
                    continue;
                }

                Array.Fill(marked, true, index, length);
                rank = Math.Max(rank, wordRank);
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
                if (name[i] == '*')
                    title.Append("**");
                else
                    title.Append(name[i]);
            }
            if (highlighting)
                title.Append('*');
            return new(entry, title.ToString());
        }

        private static int FindBestMatch(
            CompareInfo comparer,
            string name,
            ReadOnlySpan<char> word,
            CompareOptions options,
            out int length,
            out int wordRank
        )
        {
            int bestIndex = -1;
            length = 0;
            wordRank = int.MaxValue;

            int offset = 0;
            while (offset <= name.Length)
            {
                int matchOffset = comparer.IndexOf(name.AsSpan(offset), word, options, out int matchLength);
                if (matchOffset < 0)
                    break;

                int index = offset + matchOffset;
                int candidateRank =
                    index == 0 ? 1
                    : char.IsLetterOrDigit(name[index - 1]) ? 3
                    : 2;
                if (candidateRank < wordRank)
                {
                    bestIndex = index;
                    length = matchLength;
                    wordRank = candidateRank;
                    if (candidateRank <= 2)
                        break;
                }

                offset = index + (index < name.Length && char.IsSurrogatePair(name, index) ? 2 : 1);
            }

            return bestIndex;
        }
    }
}
