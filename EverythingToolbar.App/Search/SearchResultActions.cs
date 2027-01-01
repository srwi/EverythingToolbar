using System;
using System.Collections.Generic;
using System.Linq;
using EverythingToolbar.App.Helpers;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Platform;
using NLog;

namespace EverythingToolbar.App.Search
{
    public sealed class SearchResultActions(
        EverythingConnection connection,
        IClipboard clipboard,
        IShellDialogs shellDialogs,
        INotifier notifier,
        IFileLauncher fileLauncher,
        IFilePreviewer previewer,
        SearchState searchState,
        EverythingSearchLauncher launcher
    )
    {
        private static readonly ILogger Logger = ToolbarLogger.GetLogger<SearchResultActions>();

        public void Open(SearchResult r)
        {
            try
            {
                fileLauncher.Open(r.FullPathAndFileName, r.Path);
                connection.Current.Client?.IncrementRunCount(r.FullPathAndFileName);
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to open search result.");
                notifier.ShowError("MessageBoxFailedToOpen", e.Message);
            }
        }

        public void RunAsAdmin(IReadOnlyList<SearchResult> results)
        {
            foreach (SearchResult r in results)
            {
                try
                {
                    fileLauncher.OpenAsAdmin(r.FullPathAndFileName);
                    connection.Current.Client?.IncrementRunCount(r.FullPathAndFileName);
                }
                catch (OperationCanceledException)
                {
                    // The user dismissed the UAC elevation prompt; nothing to run and nothing to report.
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Failed to open search result.");
                    notifier.ShowError("MessageBoxFailedToOpen", e.Message);
                }
            }
        }

        public void OpenPath(IReadOnlyList<SearchResult> results)
        {
            if (results.Count == 0)
                return;

            try
            {
                shellDialogs.OpenParentFolderAndSelect(results.Select(r => r.FullPathAndFileName));
                foreach (SearchResult r in results)
                    connection.Current.Client?.IncrementRunCount(r.FullPathAndFileName);
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to open path.");
                notifier.ShowError("MessageBoxFailedToOpenPath", e.Message);
            }
        }

        public void OpenWith(SearchResult r)
        {
            try
            {
                shellDialogs.OpenWith(r.FullPathAndFileName);
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to open dialog.");
                notifier.ShowError("MessageBoxFailedToOpenDialog", e.Message);
            }
        }

        public void CopyToClipboard(IReadOnlyList<SearchResult> results)
        {
            if (results.Count == 0)
                return;

            try
            {
                clipboard.SetFileDropList(results.Select(r => r.FullPathAndFileName));
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to copy file.");
                notifier.ShowError("MessageBoxFailedToCopyFile", e.Message);
            }
        }

        public void CopyPathToClipboard(IReadOnlyList<SearchResult> results)
        {
            if (results.Count == 0)
                return;

            try
            {
                clipboard.SetText(string.Join(Environment.NewLine, results.Select(r => r.FullPathAndFileName)));
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to copy path.");
                notifier.ShowError("MessageBoxFailedToCopyPath", e.Message);
            }
        }

        public void CopyFileNameToClipboard(IReadOnlyList<SearchResult> results)
        {
            if (results.Count == 0)
                return;

            try
            {
                clipboard.SetText(string.Join(Environment.NewLine, results.Select(r => r.FileName)));
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to copy file name.");
                notifier.ShowError("MessageBoxFailedToCopyFileName", e.Message);
            }
        }

        public void ShowProperties(IReadOnlyList<SearchResult> results)
        {
            if (results.Count == 0)
                return;

            shellDialogs.ShowFileProperties(results.Select(r => r.FullPathAndFileName));
        }

        public void ShowWindowsContextMenu(IReadOnlyList<SearchResult> results)
        {
            if (results.Count == 0)
                return;

            shellDialogs.ShowWindowsContextMenu(results.Select(r => r.FullPathAndFileName));
        }

        public void ShowInEverything(SearchResult r)
        {
            launcher.OpenSearchInEverything(searchState, filenameToHighlight: r.FullPathAndFileName);
        }

        public void Preview(SearchResult r)
        {
            previewer.PreviewInQuickLook(r.FullPathAndFileName);
            previewer.PreviewInSeer(r.FullPathAndFileName);
        }
    }
}
