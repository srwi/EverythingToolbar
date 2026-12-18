using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using EverythingToolbar.Core.Data;
using NLog;

namespace EverythingToolbar.Platform.Search
{
    public sealed class StartMenuCatalog : IStartMenuCatalog
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private readonly object _gate = new();
        private Task<IReadOnlyList<ApplicationEntry>>? _cachedTask;
        private Task<IReadOnlyList<ApplicationEntry>>? _activeScan;
        private long _lastScan;
        private const int RefreshIntervalMilliseconds = 60_000;

        public Task<IReadOnlyList<ApplicationEntry>> GetApplicationsAsync()
        {
            lock (_gate)
            {
                if (_cachedTask != null)
                {
                    if (_activeScan == null && Environment.TickCount64 - _lastScan >= RefreshIntervalMilliseconds)
                        StartScanLocked(_cachedTask.Result);
                    return _cachedTask;
                }

                return _activeScan ?? StartScanLocked([]);
            }
        }

        private Task<IReadOnlyList<ApplicationEntry>> StartScanLocked(IReadOnlyList<ApplicationEntry> previous)
        {
            var completion = new TaskCompletionSource<IReadOnlyList<ApplicationEntry>>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            _activeScan = completion.Task;

            // Shell automation objects stay on the apartment that created them.
            var thread = new Thread(() =>
            {
                IReadOnlyList<ApplicationEntry> result;
                try
                {
                    result = Scan(previous);
                }
                catch (Exception ex)
                {
                    Logger.Warn(ex, "Could not refresh the Start menu");
                    result = previous;
                }

                lock (_gate)
                {
                    _cachedTask = Task.FromResult(result);
                    _lastScan = Environment.TickCount64;
                    _activeScan = null;
                }
                completion.SetResult(result);
            })
            {
                IsBackground = true,
                Name = "Start menu catalog",
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return _activeScan;
        }

        private static IReadOnlyList<ApplicationEntry> Scan(IReadOnlyList<ApplicationEntry> previous)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!)!;
            var entries = new Dictionary<string, ApplicationEntry>(StringComparer.OrdinalIgnoreCase);
            var folders = new Dictionary<string, dynamic?>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
            {
                string path = Environment.GetFolderPath(root);
                if (!Directory.Exists(path))
                    continue;
                var options = new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System,
                };
                foreach (string file in Directory.EnumerateFiles(path, "*.lnk", options))
                {
                    AddShortcut(shell, folders, file, entries);
                }
            }

            AddPackagedApps(shell, entries);

            HashSet<ApplicationEntry> previousEntries = new(previous);
            List<ApplicationEntry> result = new(entries.Count);
            foreach (ApplicationEntry entry in entries.Values)
                result.Add(previousEntries.TryGetValue(entry, out ApplicationEntry? cached) ? cached : entry);
            return result;
        }

        private static void AddShortcut(
            dynamic shell,
            Dictionary<string, dynamic?> folders,
            string file,
            Dictionary<string, ApplicationEntry> entries
        )
        {
            string name = Path.GetFileNameWithoutExtension(file);
            string? id = null;
            string key = file;
            try
            {
                string directory = Path.GetDirectoryName(file) ?? "";
                if (!folders.TryGetValue(directory, out dynamic? folder))
                    folders[directory] = folder = shell.NameSpace(directory);
                dynamic? item = folder?.ParseName(Path.GetFileName(file));
                string? title = item?.Name;
                if (!string.IsNullOrWhiteSpace(title))
                    name = title;
                id = item?.ExtendedProperty("System.AppUserModel.ID") as string;
                string? target = item?.ExtendedProperty("System.Link.TargetParsingPath") as string;
                string? arguments = item?.ExtendedProperty("System.Link.Arguments") as string;
                // Shortcuts with arguments can launch different profiles of the same application.
                if (!string.IsNullOrWhiteSpace(target) && string.IsNullOrEmpty(arguments))
                    key = name + "\0" + target;
            }
            catch (COMException ex)
            {
                Logger.Debug(ex, "Could not read shortcut metadata");
            }
            entries.TryAdd(key, new ApplicationEntry(name, file, id));
        }

        private static void AddPackagedApps(dynamic shell, Dictionary<string, ApplicationEntry> entries)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries.Values)
                if (!string.IsNullOrEmpty(entry.AppId))
                    ids.Add(entry.AppId);
            try
            {
                dynamic? appsFolder = shell.NameSpace("shell:AppsFolder");
                if (appsFolder == null)
                    return;
                foreach (dynamic item in appsFolder.Items())
                {
                    string? id = item.ExtendedProperty("System.AppUserModel.ID") as string;
                    string? name = item.Name;
                    if (string.IsNullOrWhiteSpace(name) || id == null || !id.Contains('!') || !ids.Add(id))
                        continue;
                    entries.TryAdd(id, new ApplicationEntry(name, @"shell:AppsFolder\" + id, id));
                }
            }
            catch (COMException ex)
            {
                Logger.Warn(ex, "Could not enumerate packaged applications");
            }
        }
    }
}
