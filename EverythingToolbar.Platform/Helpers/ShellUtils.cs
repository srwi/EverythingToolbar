using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using Windows.Win32;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.Common;

namespace EverythingToolbar.Platform.Helpers
{
    public static class ShellUtils
    {
        public static void ShowFileProperties(string path)
        {
            unsafe
            {
                fixed (char* verb = "properties")
                fixed (char* file = path)
                {
                    var info = new SHELLEXECUTEINFOW
                    {
                        cbSize = (uint)sizeof(SHELLEXECUTEINFOW),
                        fMask = 12u, // SEE_MASK_INVOKEIDLIST
                        lpVerb = verb,
                        lpFile = file,
                        nShow = 5, // SW_SHOW
                    };
                    PInvoke.ShellExecuteEx(ref info);
                }
            }
        }

        public static void ShowFileProperties(IEnumerable<string> paths)
        {
            List<string> pathList = paths.Where(p => !string.IsNullOrEmpty(p)).ToList();
            if (pathList.Count == 0)
                return;

            if (pathList.Count == 1)
            {
                ShowFileProperties(pathList[0]);
                return;
            }

            unsafe
            {
                List<nint> pidls = new(pathList.Count);
                try
                {
                    foreach (string path in pathList)
                    {
                        if (
                            PInvoke.SHParseDisplayName(path, null, out ITEMIDLIST* pidl, 0, out _).Succeeded
                            && pidl != null
                        )
                            pidls.Add((nint)pidl);
                    }

                    if (pidls.Count == 0)
                        return;

                    nint[] pidlArray = pidls.ToArray();
                    fixed (nint* pidlPtr = pidlArray)
                    {
                        if (
                            PInvoke
                                .SHCreateShellItemArrayFromIDLists(
                                    (uint)pidlArray.Length,
                                    (ITEMIDLIST**)pidlPtr,
                                    out IShellItemArray itemArray
                                )
                                .Failed
                        )
                            return;

                        try
                        {
                            Guid bhidDataObject = PInvoke.BHID_DataObject;
                            Guid iidDataObject = typeof(IDataObject).GUID;
                            itemArray.BindToHandler(null, &bhidDataObject, &iidDataObject, out object dataObjectObj);
                            if (dataObjectObj is IDataObject dataObject)
                            {
                                try
                                {
                                    PInvoke.SHMultiFileProperties(dataObject, 0);
                                }
                                finally
                                {
                                    Marshal.ReleaseComObject(dataObject);
                                }
                            }
                        }
                        finally
                        {
                            Marshal.ReleaseComObject(itemArray);
                        }
                    }
                }
                finally
                {
                    foreach (nint pidl in pidls)
                        Marshal.FreeCoTaskMem(pidl);
                }
            }
        }

        public static unsafe void CreateProcessFromCommandLine(string commandLine, string? workingDirectory = null)
        {
            var startupInfo = new STARTUPINFOW { cb = (uint)sizeof(STARTUPINFOW) };

            Span<char> mutableCommandLine = new char[commandLine.Length + 1];
            commandLine.CopyTo(mutableCommandLine);

            if (
                !PInvoke.CreateProcess(
                    null,
                    ref mutableCommandLine,
                    null,
                    null,
                    false,
                    0,
                    null,
                    workingDirectory,
                    in startupInfo,
                    out var processInformation
                )
            )
                return;

            PInvoke.CloseHandle(processInformation.hProcess);
            PInvoke.CloseHandle(processInformation.hThread);
        }

        public static void OpenWithDialog(string path)
        {
            var args = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "shell32.dll");
            args += ",OpenAs_RunDLL " + path;
            Process.Start("rundll32.exe", args);
        }

        public static unsafe void OpenParentFolderAndSelect(IEnumerable<string> paths)
        {
            foreach (
                IGrouping<string?, string> group in paths
                    .Where(p => !string.IsNullOrEmpty(p))
                    .GroupBy(Path.GetDirectoryName, StringComparer.OrdinalIgnoreCase)
            )
            {
                string? parentFolder = group.Key;
                if (string.IsNullOrEmpty(parentFolder))
                    continue;

                if (
                    PInvoke.SHParseDisplayName(parentFolder, null, out ITEMIDLIST* nativeFolder, 0, out _).Failed
                    || nativeFolder == null
                )
                    continue;

                List<nint> absolutePidls = [];
                try
                {
                    foreach (string path in group)
                    {
                        if (
                            PInvoke.SHParseDisplayName(path, null, out ITEMIDLIST* nativeFile, 0, out _).Succeeded
                            && nativeFile != null
                        )
                            absolutePidls.Add((nint)nativeFile);
                    }

                    if (absolutePidls.Count == 0)
                    {
                        if (Directory.Exists(parentFolder))
                            Process.Start(new ProcessStartInfo(parentFolder) { UseShellExecute = true });
                        continue;
                    }

                    // ILFindLastID returns a child pointer into the original PIDL, which must stay alive.
                    nint[] children = absolutePidls
                        .Select(pidl => (nint)PInvoke.ILFindLastID((ITEMIDLIST*)pidl))
                        .ToArray();
                    fixed (nint* filesToSelect = children)
                    {
                        PInvoke.SHOpenFolderAndSelectItems(
                            nativeFolder,
                            (uint)children.Length,
                            (ITEMIDLIST**)filesToSelect,
                            0
                        );
                    }
                }
                finally
                {
                    Marshal.FreeCoTaskMem((IntPtr)nativeFolder);
                    foreach (nint pidl in absolutePidls)
                        Marshal.FreeCoTaskMem(pidl);
                }
            }
        }
    }
}
