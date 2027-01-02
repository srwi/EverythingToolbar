using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Threading;
using NLog;

namespace EverythingToolbar.Launcher
{
    internal class TaskbarWindowHost
    {
        private static readonly ILogger Logger = ToolbarLogger.GetLogger<TaskbarWindowHost>();
        private readonly WindowsPolicy _windowsPolicy;
        private readonly ISettings _settings;
        private readonly SearchWindowController _controller;
        private readonly SearchHost _searchHost;

        private const int AttachRetryCount = 5;
        private static readonly TimeSpan AttachRetryInterval = TimeSpan.FromSeconds(2);

        private readonly Dictionary<IntPtr, TaskbarWindow> _windows = [];
        private readonly DispatcherTimer _refreshTimer = new() { Interval = AttachRetryInterval };
        private int _attachRetriesLeft;

        public TaskbarWindowHost(
            WindowsPolicy windowsPolicy,
            ISettings settings,
            SearchWindowController controller,
            SearchHost searchHost
        )
        {
            _windowsPolicy = windowsPolicy;
            _settings = settings;
            _controller = controller;
            _searchHost = searchHost;
            _refreshTimer.Tick += (_, _) => Refresh();
            _controller.ShortcutInvoked += SelectShortcutTarget;
        }

        public bool IsRunning => _windows.Count != 0;

        // Raised once the taskbar window is known not to be coming up, so that callers can fall back.
        // Until then a missing taskbar window means nothing: the taskbar may simply be mid-build.
        public event Action? AttachAbandoned;

        public void Create()
        {
            _attachRetriesLeft = AttachRetryCount;
            Refresh();
        }

        public void ScheduleRefresh()
        {
            if (!_windowsPolicy.IsTaskbarWindowActive())
                return;

            // Explorer may still be rebuilding the secondary taskbars when Windows broadcasts the change.
            _attachRetriesLeft = AttachRetryCount;
            _refreshTimer.Start();
        }

        private void Refresh()
        {
            _refreshTimer.Stop();
            if (!_windowsPolicy.IsTaskbarWindowActive())
                return;

            var primary = NativeMethods.FindTaskbarHandle();
            HashSet<IntPtr> handles = [];
            if (primary != IntPtr.Zero && _windowsPolicy.CanEnableTaskbarWindow())
            {
                handles.Add(primary);
                handles.UnionWith(NativeMethods.FindSecondaryTaskbarHandles());
            }

            foreach (var window in _windows.Values.ToArray())
            {
                if (!handles.Contains(window.TaskbarHandle) || !window.IsAttachedToTaskbar)
                    Remove(window);
                else if (_attachRetriesLeft == AttachRetryCount)
                    window.RefreshLayout();
            }

            foreach (var handle in handles)
            {
                if (!_windows.ContainsKey(handle))
                    Attach(handle);
            }

            if (_searchHost.ActiveTaskbarWindow == null)
                _searchHost.SetTaskbarWindow(_windows.GetValueOrDefault(primary) ?? _windows.Values.FirstOrDefault());

            // Explorer may create secondary taskbars after all currently visible taskbars have attached.
            if (_attachRetriesLeft-- > 0)
                _refreshTimer.Start();
            else if (!IsRunning)
            {
                Logger.Info("Giving up on the taskbar search box; the pinned icon stays the way in.");
                AttachAbandoned?.Invoke();
            }
        }

        private void Attach(IntPtr handle)
        {
            var window = TaskbarWindow.TryCreate(_windowsPolicy, _settings, handle);
            if (window == null)
                return;

            _windows.Add(handle, window);
            window.ActivationRequested += _searchHost.SetTaskbarWindow;
            window.Closed += OnClosed;
        }

        private void SelectShortcutTarget()
        {
            if (!IsRunning)
                return;

            var primary = NativeMethods.FindTaskbarHandle();
            var target = _settings.ShortcutOpensOnPrimaryMonitor
                ? Screen.PrimaryScreen
                : Screen.FromPoint(Cursor.Position);
            var available = _windows.Values.Where(window => window.IsPositioned && window.IsAttachedToTaskbar);
            _searchHost.SetTaskbarWindow(
                available.FirstOrDefault(window => Screen.FromHandle(window.TaskbarHandle).Equals(target))
                    ?? available.FirstOrDefault(window => window.TaskbarHandle == primary)
                    ?? available.FirstOrDefault()
            );
        }

        public void Close()
        {
            _refreshTimer.Stop();
            foreach (var window in _windows.Values.ToArray())
                Remove(window);
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            if (sender is TaskbarWindow window)
            {
                Remove(window);
                ScheduleRefresh();
            }
        }

        private void Remove(TaskbarWindow window)
        {
            _windows.Remove(window.TaskbarHandle);
            window.ActivationRequested -= _searchHost.SetTaskbarWindow;
            window.Closed -= OnClosed;
            if (_searchHost.ActiveTaskbarWindow == window)
            {
                _searchHost.SetTaskbarWindow(null);
                _controller.Hide();
            }
            window.Dispose();
        }
    }
}
