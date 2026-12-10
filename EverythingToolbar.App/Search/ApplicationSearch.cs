using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    internal static class ApplicationSearch
    {
        public static async Task<SearchQuery> PrepareQueryAsync(
            IEverythingClient client,
            IApplicationNames names,
            SearchQuery query,
            string searchTerm,
            bool matchDiacritics,
            CancellationToken cancellationToken
        )
        {
            var fileSearch = matchDiacritics ? $"diacritics:<{searchTerm}>" : searchTerm;
            if (!query.SearchText.EndsWith(fileSearch, StringComparison.Ordinal))
                return query;

            var terms = searchTerm.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var (aliasPaths, shortcuts, indexedProperties) = await Task.Run(
                () =>
                {
                    var (paths, links) = FindMatches(names, terms, query, matchDiacritics, cancellationToken);
                    return (paths, links, client.GetIndexedApplicationNameProperties(cancellationToken));
                },
                cancellationToken
            );

            var alternatives = new List<string>();
            if (aliasPaths.Count > 0)
                alternatives.Add(MatchPaths(aliasPaths));

            var diacritics = matchDiacritics ? "diacritics:" : "";
            foreach (var property in indexedProperties)
            {
                var matches = terms.Select(term => $"{diacritics}indexed:{property}:\"{term}\"");
                alternatives.Add($"<file:ext:exe {string.Join(' ', matches)}>");
            }

            var search = query.SearchText;
            if (alternatives.Count > 0)
            {
                var filter = search[..^fileSearch.Length];
                search = $"{filter}<<{fileSearch}>|{string.Join('|', alternatives)}>";
            }

            if (shortcuts.Count > 0)
            {
                var targets = shortcuts.Select(shortcut => shortcut.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var probe = query with { SearchText = $"<{search}> {MatchPaths(targets)}" };
                var matches = await client.QueryRangeAsync(probe, 0, targets.Count, cancellationToken);
                var matchedPaths = matches.Select(result => result.FullPathAndFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var duplicates = shortcuts.Where(shortcut => matchedPaths.Contains(shortcut.Target)).Select(shortcut => shortcut.Path).ToArray();
                if (duplicates.Length > 0)
                    search = $"<{search}> !{MatchPaths(duplicates)}";
            }

            return query with { SearchText = search };
        }

        private static (HashSet<string> Paths, List<ApplicationShortcut> Shortcuts) FindMatches(
            IApplicationNames names,
            string[] terms,
            SearchQuery query,
            bool matchDiacritics,
            CancellationToken cancellationToken
        )
        {
            var options = query.MatchCase ? CompareOptions.None : CompareOptions.IgnoreCase;
            if (!matchDiacritics)
                options |= CompareOptions.IgnoreNonSpace;

            bool Matches(string name) => terms.All(term => Contains(name, term, options, query.MatchWholeWord));

            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var startMenuShortcuts = names.GetStartMenuShortcuts();
            foreach (var executable in names.GetKnownExecutableNames())
            {
                if (Matches(executable.Value))
                    paths.Add(executable.Key);
            }

            var shortcuts = new List<ApplicationShortcut>();
            foreach (var shortcut in startMenuShortcuts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var matchesShortcut = Matches(shortcut.Name);
                if (matchesShortcut)
                    paths.Add(shortcut.Path);

                if (!shortcut.CanReplaceWithTarget)
                    continue;

                if (matchesShortcut)
                    paths.Add(shortcut.Target);

                if (matchesShortcut || Matches(Path.GetFileName(shortcut.Path)))
                    shortcuts.Add(shortcut);
            }

            return (paths, shortcuts);
        }

        private static bool Contains(string name, string term, CompareOptions options, bool wholeWord)
        {
            var compare = CultureInfo.InvariantCulture.CompareInfo;
            var offset = 0;
            while (offset < name.Length)
            {
                var index = compare.IndexOf(name, term, offset, options);
                if (index < 0)
                    return false;

                if (!wholeWord || (IsWordBoundary(name, index - 1) && IsWordBoundary(name, index + term.Length)))
                    return true;

                offset = index + 1;
            }

            return false;
        }

        private static bool IsWordBoundary(string name, int index) =>
            index < 0 || index >= name.Length || !char.IsLetterOrDigit(name[index]);

        private static string MatchPaths(IEnumerable<string> paths) =>
            "<" + string.Join('|', paths.Select(path => $"nocase:noww:file:filelist:\"{path}\"")) + ">";
    }
}
