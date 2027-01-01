using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using EverythingToolbar.Core.Platform;
using Peter;

namespace EverythingToolbar.Services
{
    public sealed class ShellDialogsAdapter : IShellDialogs
    {
        private readonly ThemeService _themeService;

        public ShellDialogsAdapter(ThemeService themeService)
        {
            _themeService = themeService;
        }

        public void OpenWith(string filePath)
        {
            ShellUtils.OpenWithDialog(filePath);
        }

        public void OpenParentFolderAndSelect(IEnumerable<string> filePaths)
        {
            ShellUtils.OpenParentFolderAndSelect(filePaths);
        }

        public void ShowFileProperties(IEnumerable<string> filePaths)
        {
            ShellUtils.ShowFileProperties(filePaths);
        }

        public void ShowWindowsContextMenu(IEnumerable<string> filePaths)
        {
            string[] paths = filePaths.Where(p => !string.IsNullOrEmpty(p)).ToArray();
            if (paths.Length == 0)
                return;

            var menu = new ShellContextMenu(_themeService.IsLightTheme);
            menu.ShowContextMenu(paths, Control.MousePosition);
        }

        public string? BrowseForFile(string filterLabel, string filterPattern, string? initialDirectory)
        {
            using var openFileDialog = new OpenFileDialog
            {
                Filter = $"{filterLabel}|{filterPattern}|All files (*.*)|*.*",
                FilterIndex = 1,
            };
            if (initialDirectory != null)
                openFileDialog.InitialDirectory = initialDirectory;

            return openFileDialog.ShowDialog() == DialogResult.OK ? openFileDialog.FileName : null;
        }
    }
}
