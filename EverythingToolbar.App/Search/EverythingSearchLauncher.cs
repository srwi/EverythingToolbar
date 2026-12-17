using System.IO;
using EverythingToolbar.App.Helpers;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Platform;
using NLog;

namespace EverythingToolbar.App.Search
{
    public sealed class EverythingSearchLauncher(
        INotifier notifier,
        IShellDialogs shellDialogs,
        IFileLauncher fileLauncher,
        ISettings settings,
        EverythingQueryBuilder queries
    )
    {
        private static readonly ILogger Logger = ToolbarLogger.GetLogger<EverythingSearchLauncher>();

        public void OpenSearchInEverything(SearchState searchState, string filenameToHighlight = "")
        {
            if (!File.Exists(settings.EverythingPath))
            {
                notifier.ShowInformation("MessageBoxSelectEverythingExe");

                var pickedPath = shellDialogs.BrowseForFile("Everything.exe", "Everything.exe", "c:\\");
                if (pickedPath != null)
                {
                    settings.EverythingPath = pickedPath;
                }
                else
                {
                    return;
                }
            }

            var query = queries.Build(searchState);
            var args = "";
            if (!string.IsNullOrEmpty(settings.InstanceName))
                args += " -instance \"" + settings.InstanceName + "\"";
            if (!string.IsNullOrEmpty(filenameToHighlight))
                args += " -select \"" + filenameToHighlight + "\"";
            args += " -sort \"" + query.SortBy.ToCliName() + "\"";
            args += query.SortDescending ? " -sort-descending" : " -sort-ascending";
            args += query.MatchCase ? " -case" : " -nocase";
            args += query.MatchPath ? " -matchpath" : " -nomatchpath";
            args += query.MatchWholeWord && !query.UseRegex ? " -ww" : " -noww";
            args += query.UseRegex ? " -regex" : " -noregex";
            args += " -s \"" + query.SearchText.Replace("\"", "\"\"") + "\"";

            Logger.Debug("Showing in Everything with args: " + args);
            fileLauncher.OpenWithArguments(settings.EverythingPath, args);
        }
    }
}
