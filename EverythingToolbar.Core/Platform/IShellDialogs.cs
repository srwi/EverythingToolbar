using System.Collections.Generic;

namespace EverythingToolbar.Core.Platform
{
    public interface IShellDialogs
    {
        void OpenWith(string filePath);
        void OpenParentFolderAndSelect(IEnumerable<string> filePaths);
        void ShowFileProperties(IEnumerable<string> filePaths);

        void ShowWindowsContextMenu(IEnumerable<string> filePaths);

        string? BrowseForFile(string filterLabel, string filterPattern, string? initialDirectory);
    }
}
