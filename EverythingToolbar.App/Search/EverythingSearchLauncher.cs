using System;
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
        ISettings settings
    )
    {
        private static readonly ILogger Logger = ToolbarLogger.GetLogger<EverythingSearchLauncher>();

        private bool TryEnsureEverythingPath()
        {
            if (File.Exists(settings.EverythingPath))
                return true;

            notifier.ShowInformation("MessageBoxSelectEverythingExe");

            string? pickedPath = shellDialogs.BrowseForFile("Everything.exe", "Everything*.exe", "c:\\");
            if (pickedPath == null)
                return false;

            settings.EverythingPath = pickedPath;
            return true;
        }

        public bool TryStartEverything() => TryLaunch("-startup");

        private bool TryLaunch(string args)
        {
            if (!TryEnsureEverythingPath())
                return false;

            if (!string.IsNullOrEmpty(settings.InstanceName))
                args = "-instance \"" + settings.InstanceName + "\" " + args;

            try
            {
                Logger.Debug("Starting Everything with args: " + args);
                fileLauncher.OpenWithArguments(settings.EverythingPath, args);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to start Everything.");
                notifier.ShowError("MessageBoxFailedToRunCommand", e.Message);
                return false;
            }
        }

        public void OpenSearchInEverything(SearchState searchState, string filenameToHighlight = "")
        {
            var searchTerm = searchState.BuildSearchTerm();
            var args = "";
            if (!string.IsNullOrEmpty(filenameToHighlight))
                args += " -select \"" + filenameToHighlight + "\"";
            args += " -sort \"" + searchState.EffectiveSortBy.ToCliName() + "\"";
            args += searchState.EffectiveIsSortDescending ? " -sort-descending" : " -sort-ascending";
            args += searchState.IsMatchCase ? " -case" : " -nocase";
            args += searchState.IsMatchPath ? " -matchpath" : " -nomatchpath";
            args += searchState.IsMatchWholeWord && !searchState.IsRegExEnabled ? " -ww" : " -noww";
            args += searchState.IsRegExEnabled ? " -regex" : " -noregex";
            args += " -s \"" + searchTerm.Replace("\"", "\"\"") + "\"";

            TryLaunch(args);
        }
    }
}
