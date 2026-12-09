using System.Collections.Generic;
using EverythingToolbar.Core.Data;

namespace EverythingToolbar.Core.Search
{
    public interface IApplicationNames
    {
        IReadOnlyList<ApplicationShortcut> GetStartMenuShortcuts();
        IEnumerable<KeyValuePair<string, string>> GetKnownExecutableNames();
        string? GetDisplayName(SearchResult result);
    }

    public sealed record ApplicationShortcut(string Path, string Name, string Target, bool CanReplaceWithTarget);
}
