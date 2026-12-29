using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Config.Net;
using EverythingToolbar.App;
using EverythingToolbar.App.Search;
using EverythingToolbar.App.Services;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Search;
using EverythingToolbar.Core.Services;

static void Check(bool condition, [CallerArgumentExpression(nameof(condition))] string? expression = null)
{
    if (!condition)
        throw new InvalidOperationException(expression);
}

var store = new ConfigurationBuilder<IToolbarSettings>().UseInMemoryDictionary();
ISettings Open() => SettingsProxy.Create(store.Build());
var settings = Open();
Check(!settings.IsHideHiddenResults);

var names = new Names();
var defaults = new DefaultFilterProvider(names, settings);
var imports = new EverythingFilterProvider(names, null!, null!, settings);
var filters = new FilterProvider(defaults, imports, settings);
var client = new RecordingClient();
// History and imported filters stay disabled so the test never opens the user's files.
var state = new SearchState(null!, filters, settings, client);
var filter = new Filter
{
    Name = "Documents",
    Search = "ext:txt|ext:pdf",
    SortBy = SortBy.Size,
    SortDescending = true,
};
state.Filter = filter;
state.SearchTerm = "one|two";
settings.IsHideResultOmissions = true;
using (var session = new SearchSession(state, client, settings))
{
    session.Start();
    session.IsAsync = false;
    var original = client.Counts.Single();
    Check(original.SearchText == "ext:txt|ext:pdf one|two");

    settings.IsHideHiddenResults = true;
    settings.IsHideHiddenResults = true;
    Check(Open().IsHideHiddenResults);
    Check(ReferenceEquals(state.Filter, filter) && state.SearchTerm == "one|two");
    Check(client.Counts.Count == 2 && session.TotalCount == 513);
    var query = client.Counts.Last();
    Check(query == original with { SearchText = "<ext:txt|ext:pdf> <one|two> !attrib:H" });
    foreach (var index in new[] { 0, 256, 512 })
        _ = session.Results![index];
    Check(client.Pages.SequenceEqual([(query, 0), (query, 256), (query, 512)]));

    settings.IsHideHiddenResults = false;
    Check(!Open().IsHideHiddenResults && client.Counts.Last() == original);
    settings.IsHideEmptySearchResults = true;
    settings.IsHideHiddenResults = true;
    Check(session.Results == null && session.TotalCount == 0 && client.Counts.Count == 3);
    settings.IsHideEmptySearchResults = false;
    Check(session.Results != null && client.Counts.Last().SearchText == "<ext:txt|ext:pdf> !attrib:H");
}

state.Filter = defaults.AllFilter;
Check(state.BuildSearchTerm() == "!attrib:H");

// An unfinished quote must not swallow the group delimiter or the attribute constraint.
state.SearchTerm = ".git|";
Check(state.BuildSearchTerm() == "<.git|> !attrib:H");
state.SearchTerm += "\"";
Check(state.BuildSearchTerm() == """<.git|""> !attrib:H""");
state.SearchTerm += "LICENSE";
Check(state.BuildSearchQuery().SearchText == """<.git|"LICENSE"> !attrib:H""");
Check(state.SearchTerm == ".git|\"LICENSE");
state.SearchTerm = "\"LICENSE";
Check(state.BuildSearchQuery().SearchText == """<"LICENSE"> !attrib:H""");
settings.IsHideHiddenResults = false;
Check(state.BuildSearchTerm() == "\"LICENSE");
settings.IsHideHiddenResults = true;

state.SearchTerm = ".git|<";
Check(state.BuildSearchTerm() == "<.git|<>> !attrib:H");
state.SearchTerm += "LICENSE";
Check(state.BuildSearchTerm() == "<.git|<LICENSE>> !attrib:H");
state.SearchTerm = ".git>|LICENSE";
Check(state.BuildSearchTerm() == "<<.git>|LICENSE> !attrib:H");
state.SearchTerm = "case:<\"a>b\"|\"x|y\"";
Check(state.BuildSearchTerm() == """<case:<"a>b"|"x|y">> !attrib:H""");
state.SearchTerm = "\"<LICENSE";
Check(state.BuildSearchTerm() == """<"<LICENSE"> !attrib:H""");
state.SearchTerm = "size:<4";
Check(state.BuildSearchTerm() == "<size:<4> !attrib:H");
state.SearchTerm = "len:>2 dm:<tomorrow";
Check(state.BuildSearchTerm() == "<len:>2 dm:<tomorrow> !attrib:H");

filters.Filters.Add(new Filter { Macro = "pick", Search = "alpha|beta" });
state.SearchTerm = "pick:amp:gamma";
Check(state.BuildSearchTerm() == "<alpha|beta &gamma> !attrib:H");
client.Version = new Version(1, 5);
settings.IsMatchPrefix = true;
Check(state.BuildSearchTerm() == "<prefix:<alpha|beta &gamma>> !attrib:H");

filters.Filters.Add(new Filter { Macro = "group", Search = "alpha|<beta" });
state.Filter = new Filter { Name = "Partial", Search = "group:doc", IsMatchCase = true };
state.SearchTerm = "group:\"LICENSE";
Check(state.BuildSearchTerm() == """<case:<alpha|<beta doc>>> <prefix:<alpha|<beta "LICENSE">>> !attrib:H""");

state.Filter = new Filter { Name = "Pattern", Search = "^(a|b)$", IsRegExEnabled = true };
state.SearchTerm = "";
Check(state.BuildSearchTerm() == """<regex:"^(a|b)$"> !attrib:H""");

state.Filter = defaults.AllFilter;
settings.IsMatchPath = settings.IsMatchCase = settings.IsMatchWholeWord = true;
settings.IsRegExEnabled = true;
Check(state.BuildSearchTerm() == "!attrib:H");
state.SearchTerm = """^(alpha|b [^"]+)\.txt$""";
var regex = state.BuildSearchQuery();
Check(regex.SearchText == """regex:"^(alpha|b [^\x22]+)\.txt$" !attrib:H""");
Check(!regex.UseRegex && !regex.MatchWholeWord && regex.MatchPath && regex.MatchCase);
Check(!state.IsRegExEnabled && !state.IsMatchWholeWord && settings.IsRegExEnabled);
state.SearchTerm = """^(hidden|[^\"]+)-etb-845\.txt$""";
Check(state.BuildSearchTerm() == """regex:"^(hidden|[^\x22]+)-etb-845\.txt$" !attrib:H""");
settings.IsHideHiddenResults = false;
Check(state.BuildSearchQuery() is { UseRegex: true, MatchWholeWord: true });
Check(state.BuildSearchTerm() == state.SearchTerm);
Console.WriteLine("Hidden results checks passed.");

sealed class Names : IFilterNames
{
    public string All => nameof(All);
    public string File => nameof(File);
    public string Folder => nameof(Folder);
    public string Audio => nameof(Audio);
    public string Compressed => nameof(Compressed);
    public string Document => nameof(Document);
    public string Executable => nameof(Executable);
    public string Picture => nameof(Picture);
    public string Video => nameof(Video);
}

sealed class RecordingClient : IEverythingClient
{
    public Version Version { get; set; } = new(1, 4);
    public List<SearchQuery> Counts { get; } = [];
    public List<(SearchQuery Query, int Offset)> Pages { get; } = [];

    public int QueryCountSync(SearchQuery query, int pageSize, CancellationToken token)
    {
        Counts.Add(query);
        return 2 * pageSize + 1;
    }

    public Task<int> QueryCountAsync(SearchQuery query, int pageSize, CancellationToken token) =>
        Task.FromResult(QueryCountSync(query, pageSize, token));

    public IList<SearchResult> QueryRangeSync(SearchQuery query, int startIndex, int pageSize, CancellationToken token)
    {
        Pages.Add((query, startIndex));
        return [];
    }

    public Task<IList<SearchResult>> QueryRangeAsync(
        SearchQuery query,
        int startIndex,
        int pageSize,
        CancellationToken token
    ) => throw new NotSupportedException();

    public bool TryReadCachedFirstPage(SearchQuery query, out IList<SearchResult> results)
    {
        results = [];
        return false;
    }

    public Version GetEverythingVersion() => Version;

    public void SetInstanceName(string name) => throw new NotSupportedException();

    public void IncrementRunCount(string path) => throw new NotSupportedException();

    public bool GetIsFastSort(SortBy sortBy, bool descending) => throw new NotSupportedException();
}
