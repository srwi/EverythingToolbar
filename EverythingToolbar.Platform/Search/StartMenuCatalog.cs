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
        private Task<IReadOnlyList<ApplicationEntry>>? _scan;
        private long _lastScan;
        private const int RefreshIntervalMilliseconds = 60_000;

        public Task<IReadOnlyList<ApplicationEntry>> GetApplicationsAsync()
        {
            lock (_gate)
            {
                if (
                    _scan is { IsCompleted: false }
                    || (_scan != null && Environment.TickCount64 - _lastScan < RefreshIntervalMilliseconds)
                )
                    return _scan;

                IReadOnlyList<ApplicationEntry> previous = _scan?.Result ?? [];
                var completion = new TaskCompletionSource<IReadOnlyList<ApplicationEntry>>(
                    TaskCreationOptions.RunContinuationsAsynchronously
                );
                // Shell automation objects stay on the apartment that created them.
                var thread = new Thread(() =>
                {
                    try
                    {
                        completion.SetResult(Scan());
                    }
                    catch (Exception ex)
                    {
                        Logger.Warn(ex, "Could not refresh the Start menu");
                        completion.SetResult(previous);
                    }
                })
                {
                    IsBackground = true,
                    Name = "Start menu catalog",
                };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                _lastScan = Environment.TickCount64;
                return _scan = completion.Task;
            }
        }

        private static IReadOnlyList<ApplicationEntry> Scan()
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!)!;
            var entries = new Dictionary<string, ApplicationEntry>(StringComparer.OrdinalIgnoreCase);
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
                    AddShortcut(shell, file, entries);
                }
            }

            AddPackagedApps(shell, entries);
            return new List<ApplicationEntry>(entries.Values);
        }

        private static void AddShortcut(dynamic shell, string file, Dictionary<string, ApplicationEntry> entries)
        {
            string name = Path.GetFileNameWithoutExtension(file);
            string? id = null;
            string key = file;
            try
            {
                dynamic? folder = shell.NameSpace(Path.GetDirectoryName(file));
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
