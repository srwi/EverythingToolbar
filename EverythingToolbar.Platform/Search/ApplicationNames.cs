using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using IPersistFile = System.Runtime.InteropServices.ComTypes.IPersistFile;
using EverythingToolbar.Core.Data;
using Windows.Win32.UI.Shell;

namespace EverythingToolbar.Platform.Search
{
    public sealed class ApplicationNames : IApplicationNames
    {
        private const int CacheCapacity = 2048;
        private const uint RawPath = 4;
        private const uint RunAsUser = 0x2000;

        private static readonly Type ShellLinkType = Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"))!;
        private static readonly TimeSpan ShortcutRefreshInterval = TimeSpan.FromMinutes(1);

        private readonly object _shortcutLock = new();
        private IReadOnlyList<ApplicationShortcut> _shortcuts = [];
        private DateTime _nextShortcutRefresh;

        private readonly object _cacheLock = new();
        private readonly Dictionary<string, (long Size, long Modified, string? Name)> _executables =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly Queue<string> _cacheOrder = new();

        public IReadOnlyList<ApplicationShortcut> GetStartMenuShortcuts()
        {
            lock (_shortcutLock)
            {
                if (DateTime.UtcNow < _nextShortcutRefresh)
                    return _shortcuts;

                var shortcuts = new List<ApplicationShortcut>();
                ReadStartMenu(Environment.SpecialFolder.Programs, shortcuts);
                ReadStartMenu(Environment.SpecialFolder.CommonPrograms, shortcuts);
                foreach (var target in shortcuts.Select(shortcut => shortcut.Target).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        var file = new FileInfo(target);
                        GetExecutableName(target, file.Length, file.LastWriteTimeUtc.ToFileTimeUtc());
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }

                _shortcuts = shortcuts;
                _nextShortcutRefresh = DateTime.UtcNow + ShortcutRefreshInterval;
                return _shortcuts;
            }
        }

        public IEnumerable<KeyValuePair<string, string>> GetKnownExecutableNames()
        {
            lock (_cacheLock)
            {
                return _executables
                    .Where(entry => entry.Value.Name != null)
                    .Select(entry => KeyValuePair.Create(entry.Key, entry.Value.Name!))
                    .ToArray();
            }
        }

        public string? GetDisplayName(SearchResult result)
        {
            if (!result.IsFile)
                return null;

            var path = result.FullPathAndFileName;
            if (IsExecutable(path))
            {
                var modified = ((long)result.DateModified.dwHighDateTime << 32) | (uint)result.DateModified.dwLowDateTime;
                return GetExecutableName(path, result.FileSize, modified)
                    ?? GetStartMenuShortcuts().FirstOrDefault(shortcut =>
                        shortcut.CanReplaceWithTarget && SamePath(shortcut.Target, path)
                    )?.Name;
            }

            if (Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                return (GetStartMenuShortcuts().FirstOrDefault(shortcut => SamePath(shortcut.Path, path))
                    ?? ReadShortcut(path))?.Name;
            }

            return null;
        }

        private string? GetExecutableName(string path, long size, long modified)
        {
            lock (_cacheLock)
            {
                if (_executables.TryGetValue(path, out var cached)
                    && cached.Size == size && cached.Modified == modified)
                    return cached.Name;
            }

            string? name = null;
            try
            {
                var version = FileVersionInfo.GetVersionInfo(path);
                var fileName = Path.GetFileName(path);
                name = CleanName(version.FileDescription, fileName) ?? CleanName(version.ProductName, fileName);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception) { }

            lock (_cacheLock)
            {
                if (!_executables.ContainsKey(path))
                {
                    if (_executables.Count >= CacheCapacity)
                        _executables.Remove(_cacheOrder.Dequeue());

                    _cacheOrder.Enqueue(path);
                }

                _executables[path] = (size, modified, name);
            }

            return name;
        }

        private static string? CleanName(string? value, string fileName)
        {
            var name = value?.Trim();
            return string.IsNullOrEmpty(name) || name.Any(char.IsControl) || SamePath(name, fileName) ? null : name;
        }

        private static void ReadStartMenu(Environment.SpecialFolder folder, List<ApplicationShortcut> shortcuts)
        {
            var directory = Environment.GetFolderPath(folder);
            if (directory.Length == 0)
                return;

            try
            {
                var options = new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.ReparsePoint,
                };
                foreach (var path in Directory.EnumerateFiles(directory, "*.lnk", options))
                {
                    if (ReadShortcut(path) is { } shortcut)
                        shortcuts.Add(shortcut);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static unsafe ApplicationShortcut? ReadShortcut(string path)
        {
            object? link = null;
            try
            {
                link = Activator.CreateInstance(ShellLinkType);
                if (link is not IShellLinkW shellLink)
                    return null;

                ((IPersistFile)link).Load(path, 0);
                const int bufferLength = 32768;
                var buffer = stackalloc char[bufferLength];
                buffer[0] = '\0';
                shellLink.GetPath(buffer, bufferLength, null, RawPath);
                var target = Environment.ExpandEnvironmentVariables(new string(buffer));
                if (!Path.IsPathFullyQualified(target) || !IsExecutable(target) || !File.Exists(target))
                    return null;

                shellLink.GetArguments(buffer, bufferLength);
                var hasArguments = buffer[0] != '\0';
                buffer[0] = '\0';
                shellLink.GetWorkingDirectory(buffer, bufferLength);
                var directory = Environment.ExpandEnvironmentVariables(new string(buffer));
                var canReplace = false;
                if (!hasArguments
                    && (directory.Length == 0 || SamePath(Path.TrimEndingDirectorySeparator(directory), Path.GetDirectoryName(target)))
                    && link is IShellLinkDataList dataList)
                {
                    dataList.GetFlags(out var flags);
                    canReplace = (flags & RunAsUser) == 0;
                }

                return new ApplicationShortcut(path, Path.GetFileNameWithoutExtension(path), target, canReplace);
            }
            catch (COMException)
            {
                return null;
            }
            finally
            {
                if (link != null)
                    Marshal.ReleaseComObject(link);
            }
        }

        private static bool IsExecutable(string path) =>
            Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase);

        private static bool SamePath(string? first, string? second) =>
            string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
    }
}
