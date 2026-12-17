using System;
using System.Collections.Generic;
using System.Linq;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Properties;

namespace EverythingToolbar.Search
{
    public enum ResultAction
    {
        Open,
        OpenPath,
        RunAsAdmin,
        OpenWith,
        ShowInEverything,
        CopyPath,
        CopyFileName,
        CopyFile,
        Properties,
        WindowsContextMenu,
        Preview,
        Drag,
    }

    public sealed record ResultActionItem(ResultAction Action, string Label, string Glyph, bool ShowInPreview = false);

    internal static class ResultActions
    {
        private static readonly HashSet<string> ExecutableExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            "exe",
            "bat",
            "cmd",
        };

        private static readonly ResultActionItem[][] Groups =
        [
            [
                new(ResultAction.Open, Resources.ContextMenuOpen, "\uE8A5", true),
                new(ResultAction.OpenPath, Resources.ContextMenuOpenPath, "\uE838", true),
                new(ResultAction.RunAsAdmin, Resources.ContextMenuRunAsAdmin, "\uE7EF"),
                new(ResultAction.OpenWith, Resources.ContextMenuOpenWith, "\uE7AC", true),
                new(ResultAction.ShowInEverything, Resources.ContextMenuShowInEverything, "\uF78B", true),
            ],
            [
                new(ResultAction.CopyPath, Resources.ContextMenuCopyFullName, ""),
                new(ResultAction.CopyFileName, Resources.ContextMenuCopyFileName, ""),
                new(ResultAction.CopyFile, Resources.ContextMenuCopyFile, "\uE8C8"),
                new(ResultAction.Properties, Resources.ContextMenuProperties, "\uE946", true),
            ],
            [new(ResultAction.WindowsContextMenu, Resources.ContextMenuOpenWinContext, "\uE712")],
        ];

        public static bool CanExecute(ResultAction action, SearchResultItem? result) =>
            result switch
            {
                LaunchResult => action == ResultAction.Open,
                SearchResult file when action == ResultAction.RunAsAdmin => file.IsFile
                    && ExecutableExtensions.Contains(file.Extension),
                SearchResult => true,
                _ => false,
            };

        public static string? DragPath(SearchResultItem? result) =>
            CanExecute(ResultAction.Drag, result) && result is SearchResult file ? file.FullPathAndFileName : null;

        public static IEnumerable<ResultActionItem> ForPreview(SearchResultItem result) =>
            Groups.SelectMany(group => group).Where(item => item.ShowInPreview && CanExecute(item.Action, result));

        public static IEnumerable<ResultActionItem[]> ForMenu(SearchResultItem result) =>
            Groups
                .Select(group => group.Where(item => CanExecute(item.Action, result)).ToArray())
                .Where(group => group.Length > 0);
    }
}
