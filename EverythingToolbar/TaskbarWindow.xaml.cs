using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using NLog;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;

namespace EverythingToolbar
{
    public partial class TaskbarWindow : IDisposable
    {
        private static readonly ILogger Logger = ToolbarLogger.GetLogger<TaskbarWindow>();
        private readonly ISettings _settings;
        private readonly WindowsPolicy _windowsPolicy;

        private readonly IntPtr _taskbarHandle;
        private HWND _handle;
        private bool _disposed;
        private TaskbarWindowAnimator? _animator;

        private WINEVENTPROC? _taskbarEventCallback;
        private HWINEVENTHOOK _taskbarLocationHook;
        private HwndSource? _shellHookWindow;
        private int _shellHookMessage;
        private WINEVENTPROC? _windowEventCallback;
        private HWINEVENTHOOK _windowCloakHook;
        private readonly DispatcherTimer _repositionTimer;
        private readonly TaskbarLayoutProbe _layoutProbe = new();
        private DateTime _settleDeadline;
        private bool _refreshLayoutElements = true;
        private int? _lastTrayLeft;
        private int? _lastGapLeft;
        private bool _isMeasuring;
        private bool? _pendingMeasurement;
        private int _failedMeasurements;

        private const double MaxSearchBoxWidthDip = 240;

        // Narrower than this the full search box cannot comfortably fit, so it switches to icon mode.
        private const double MinSearchBoxWidthDip = 120;

        // Baseline taskbar height (default Win11 taskbar). Margins and widget height scale
        // proportionally so the search box adapts when the taskbar is made slimmer (e.g. the
        // "Show smaller taskbar buttons" / TaskbarSi setting introduced in Windows 11 26H2).
        private const double SearchBoxVerticalMarginFraction = 0.125; // 12.5% of taskbar height
        private const double IconButtonMarginFraction = 0.09375; // ~9.4% of taskbar height
        private const double MinWidgetHeightAbsoluteDip = 20;
        private const double MaxWidgetHeightDip = 48;
        private const double HorizontalPaddingDip = 8;

        private const int RepositionIntervalMilliseconds = 150;

        // A measurement can fail while the taskbar rebuilds the elements it reads. Retried a few times
        // rather than waiting for the next taskbar event, which may not come.
        private const int MaxMeasurementRetries = 3;

        private const int ObjIdWindow = 0;
        private const int ChildIdSelf = 0;

        // Getting out of the way of a growing tray is a little quicker than the usual move, so the box
        // clears the tray right away.
        private static readonly TimeSpan TrayMoveDuration = TimeSpan.FromMilliseconds(150);

        // The taskbar reports a layout change before it animates the buttons into their new places.
        // On window close the only event arrives well before the reflow even starts, so a single
        // measurement would read the old geometry. Keep re-measuring for this long instead.
        private static readonly TimeSpan TaskbarSettleWindow = TimeSpan.FromMilliseconds(1200);

        public bool IsAttachedToTaskbar => !_handle.IsNull && PInvoke.GetParent(_handle) == (HWND)_taskbarHandle;

        public IntPtr TaskbarHandle => _taskbarHandle;
        public bool IsPositioned => _animator?.Target != null;
        public event Action<TaskbarWindow>? ActivationRequested;

        internal void RequestActivation() => ActivationRequested?.Invoke(this);

        public static TaskbarWindow? TryCreate(WindowsPolicy windowsPolicy, ISettings settings, IntPtr taskbarHandle)
        {
            TaskbarWindow? window = null;
            try
            {
                window = new TaskbarWindow(windowsPolicy, settings, taskbarHandle);
                new WindowInteropHelper(window).EnsureHandle();
                if (window.IsAttachedToTaskbar)
                {
                    window.Show();
                    return window;
                }
                Logger.Warn("Could not attach search box to taskbar {Handle}", taskbarHandle);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Failed to show search box on taskbar {Handle}", taskbarHandle);
            }

            window?.Dispose();
            return null;
        }

        private TaskbarWindow(WindowsPolicy windowsPolicy, ISettings settings, IntPtr taskbarHandle)
        {
            _windowsPolicy = windowsPolicy;
            _settings = settings;
            _taskbarHandle = taskbarHandle;

            InitializeComponent();
            ShowActivated = false;
            ToolbarControl.SetActiveToolbar(false);
            ToolbarControl.TaskbarWindow = this;

            _repositionTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(RepositionIntervalMilliseconds),
            };
            _repositionTimer.Tick += OnRepositionTick;

            Loaded += OnLoaded;
            _settings.PropertyChanged += OnSettingsChanged;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            _handle = (HWND)new WindowInteropHelper(this).Handle;
            _animator = new TaskbarWindowAnimator(_handle, () => _windowsPolicy.IsEffectiveAnimationsDisabled);

            SetupAsTaskbarChild();
            if (IsAttachedToTaskbar)
                TaskbarComMessageFilter.Register(_handle);
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            Detach();
            try
            {
                Close();
            }
            catch (Exception ex)
            {
                Logger.Debug(ex, "Taskbar window may already have been destroyed by Explorer");
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            Detach();
            base.OnClosed(e);
        }

        // Explorer can destroy its child HWND without WPF ever raising Closed.
        private void Detach()
        {
            if (_disposed)
                return;
            _disposed = true;
            _settings.PropertyChanged -= OnSettingsChanged;
            _repositionTimer.Stop();
            _animator?.StopAnimation();
            UnhookTaskbarEvents();
            if (_handle.IsNull)
                return;

            try
            {
                TaskbarComMessageFilter.Unregister(_handle);
            }
            catch (Exception error)
            {
                Logger.Error(error, "Could not restore the OLE message filter");
            }
            _handle = HWND.Null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            // Do not cover the Start button while waiting for the first usable layout.
            _animator?.Hide();
            RefreshLayout();
        }

        private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(_settings.TaskbarWindowAlignment) or nameof(_settings.IsForceCenterAlignment))
            {
                UpdatePosition();
            }
        }

        public void RefreshLayout()
        {
            _lastTrayLeft = null;
            _lastGapLeft = null;
            _refreshLayoutElements = true;
            RestartRepositionTimer();
        }

        private void SetupAsTaskbarChild()
        {
            try
            {
                if (_handle.IsNull)
                    return;

                var style = (WINDOW_STYLE)PInvoke.GetWindowLong(_handle, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
                style = (style & ~WINDOW_STYLE.WS_POPUP) | WINDOW_STYLE.WS_CHILD;
                PInvoke.SetWindowLong(_handle, WINDOW_LONG_PTR_INDEX.GWL_STYLE, (int)style);

                var exStyle = (WINDOW_EX_STYLE)PInvoke.GetWindowLong(_handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
                exStyle |= WINDOW_EX_STYLE.WS_EX_TOOLWINDOW;
                PInvoke.SetWindowLong(_handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, (int)exStyle);

                PInvoke.SetParent(_handle, (HWND)_taskbarHandle);
                if (!IsAttachedToTaskbar)
                    return;

                HookTaskbarEvents();
                HookWindowEvents();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to setup as taskbar child");
            }
        }

        private void HookTaskbarEvents()
        {
            if (_taskbarHandle == IntPtr.Zero || _taskbarEventCallback != null)
                return;

            uint threadId = NativeMethods.GetWindowThreadProcessId(_taskbarHandle, out uint processId);
            if (threadId == 0)
                return;

            // Scope the hook to the taskbar's own thread so we only hear about its layout changes
            // (the taskbar moving/resizing on auto-hide, alignment switching, remaining buttons
            // shifting) rather than every window on the desktop.
            _taskbarEventCallback = OnTaskbarEvent;
            _taskbarLocationHook = PInvoke.SetWinEventHook(
                PInvoke.EVENT_OBJECT_LOCATIONCHANGE,
                PInvoke.EVENT_OBJECT_LOCATIONCHANGE,
                default(HMODULE),
                _taskbarEventCallback,
                processId,
                threadId,
                PInvoke.WINEVENT_OUTOFCONTEXT
            );
        }

        /// <summary>
        /// Windows 11 lays the task buttons out in XAML, so a button that comes or goes moves no window the
        /// location hook can see. The shell hook reports windows that get or lose a button, and the cloak hook covers
        /// windows on another virtual desktop or of a suspended app.
        /// </summary>
        private void HookWindowEvents()
        {
            if (_shellHookWindow == null)
            {
                _shellHookMessage = (int)PInvoke.RegisterWindowMessage("SHELLHOOK");
                _shellHookWindow = new HwndSource(
                    new HwndSourceParameters("EverythingToolbarShellHook")
                    {
                        WindowStyle = 0,
                        ExtendedWindowStyle = (int)WINDOW_EX_STYLE.WS_EX_TOOLWINDOW,
                    }
                );
                _shellHookWindow.AddHook(OnShellHookMessage);
                if (!PInvoke.RegisterShellHookWindow((HWND)_shellHookWindow.Handle))
                    Logger.Warn("Could not register for shell hook messages");
            }

            if (_windowEventCallback == null)
            {
                _windowEventCallback = OnWindowEvent;
                _windowCloakHook = PInvoke.SetWinEventHook(
                    PInvoke.EVENT_OBJECT_CLOAKED,
                    PInvoke.EVENT_OBJECT_UNCLOAKED,
                    default(HMODULE),
                    _windowEventCallback,
                    0,
                    0,
                    PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS
                );
            }
        }

        private void UnhookTaskbarEvents()
        {
            if (_taskbarEventCallback != null)
            {
                PInvoke.UnhookWinEvent(_taskbarLocationHook);
                _taskbarLocationHook = default;
                _taskbarEventCallback = null;
            }

            if (_windowEventCallback != null)
            {
                PInvoke.UnhookWinEvent(_windowCloakHook);
                _windowCloakHook = default;
                _windowEventCallback = null;
            }

            if (_shellHookWindow != null)
            {
                PInvoke.DeregisterShellHookWindow((HWND)_shellHookWindow.Handle);
                _shellHookWindow.RemoveHook(OnShellHookMessage);
                _shellHookWindow.Dispose();
                _shellHookWindow = null;
            }
        }

        /// <summary>
        /// When Explorer restarts, the taskbar takes this window with it without raising Closed, so the hooks of such an
        /// orphaned instance release themselves.
        /// </summary>
        private bool ReleaseHooksIfOrphaned()
        {
            if (PInvoke.IsWindow(_handle))
                return false;

            Dispatcher.BeginInvoke(UnhookTaskbarEvents);
            return true;
        }

        private IntPtr OnShellHookMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != _shellHookMessage || ReleaseHooksIfOrphaned())
                return IntPtr.Zero;

            if (
                (uint)wParam
                is PInvoke.HSHELL_WINDOWCREATED
                    or PInvoke.HSHELL_WINDOWDESTROYED
                    or PInvoke.HSHELL_WINDOWREPLACED
            )
                OnTaskButtonsChanged();

            return IntPtr.Zero;
        }

        private void OnWindowEvent(
            HWINEVENTHOOK hWinEventHook,
            uint eventType,
            HWND hwnd,
            int idObject,
            int idChild,
            uint idEventThread,
            uint dwmsEventTime
        )
        {
            if (
                idObject != ObjIdWindow
                || idChild != ChildIdSelf
                || hwnd.IsNull
                || !HasTaskbarButton(hwnd)
                || ReleaseHooksIfOrphaned()
            )
                return;

            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(OnTaskButtonsChanged);
                return;
            }

            OnTaskButtonsChanged();
        }

        /// <summary>
        /// Task buttons coming and going leave the tray where it is, so the slow search for its icons is skipped.
        /// </summary>
        private void OnTaskButtonsChanged()
        {
            _refreshLayoutElements = false;
            RestartRepositionTimer();
        }

        /// <summary>
        /// The taskbar's own rule: a visible top-level window that is either unowned and not a tool window, or asks
        /// for a button with WS_EX_APPWINDOW. Cloaking leaves a window visible in this sense.
        /// </summary>
        private static bool HasTaskbarButton(HWND hwnd)
        {
            if (!PInvoke.IsWindowVisible(hwnd))
                return false;

            var style = (WINDOW_STYLE)PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
            if ((style & WINDOW_STYLE.WS_CHILD) != 0)
                return false;

            var exStyle = (WINDOW_EX_STYLE)PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
            if ((exStyle & WINDOW_EX_STYLE.WS_EX_APPWINDOW) != 0)
                return true;

            return (exStyle & WINDOW_EX_STYLE.WS_EX_TOOLWINDOW) == 0
                && PInvoke.GetWindow(hwnd, GET_WINDOW_CMD.GW_OWNER).IsNull;
        }

        private void OnTaskbarEvent(
            HWINEVENTHOOK hWinEventHook,
            uint eventType,
            HWND hwnd,
            int idObject,
            int idChild,
            uint idEventThread,
            uint dwmsEventTime
        )
        {
            // The taskbar emits location changes in bursts; coalesce them and reposition once they
            // stop. Marshal onto the UI thread to touch the timer.
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(RestartRepositionTimer);
                return;
            }

            RestartRepositionTimer();
        }

        private void RestartRepositionTimer()
        {
            FollowTray();
            _settleDeadline = DateTime.UtcNow + TaskbarSettleWindow;

            // Measure on the first event of a burst instead of only once it has died down, so a growing icon
            // cluster pushes the box aside while it grows. The settle loop below follows the rest of the reflow.
            if (!_repositionTimer.IsEnabled && !_isMeasuring)
                UpdatePosition(refreshLayoutElements: false);

            _repositionTimer.Stop();
            _repositionTimer.Start();
        }

        private void OnRepositionTick(object? sender, EventArgs e)
        {
            _repositionTimer.Stop();

            var refreshElements = _refreshLayoutElements;
            _refreshLayoutElements = true;
            UpdatePosition(refreshElements);
        }

        private void UpdatePosition(bool refreshLayoutElements = true)
        {
            if (!IsLoaded || _handle.IsNull || !_settings.TaskbarWindowEnabled)
                return;

            if (!IsAttachedToTaskbar)
                return;

            if (!TryGetVisibleTaskbarRect(_taskbarHandle, out var taskbarRect))
            {
                if (DateTime.UtcNow < _settleDeadline)
                    _repositionTimer.Start();
                return;
            }

            // One measurement at a time: the probe's element cache is not shared between threads, and a result
            // that is dropped because a newer one started would leave the box behind for as long as events keep
            // coming. A request that arrives meanwhile runs once the current one is applied.
            if (_isMeasuring)
            {
                _pendingMeasurement = (_pendingMeasurement ?? false) || refreshLayoutElements;
                return;
            }

            _isMeasuring = true;
            var taskbarHandle = _taskbarHandle;

            // Measuring the taskbar walks its automation tree, which is far too slow for the UI thread.
            Task.Run(() =>
            {
                var layout = _layoutProbe.Measure(taskbarHandle, refreshLayoutElements);
                Dispatcher.BeginInvoke(() =>
                {
                    _isMeasuring = false;
                    ApplyMeasuredLayout(taskbarHandle, layout);

                    if (_pendingMeasurement is { } refresh)
                    {
                        _pendingMeasurement = null;
                        UpdatePosition(refresh);
                    }
                });
            });
        }

        private void ApplyMeasuredLayout(IntPtr taskbarHandle, TaskbarLayout? measured)
        {
            // Drop the result if the box went away meanwhile.
            if (!IsLoaded || !IsAttachedToTaskbar)
                return;

            // Re-check until the taskbar has finished moving; a new burst of events pushes the deadline.
            if (DateTime.UtcNow < _settleDeadline)
            {
                _refreshLayoutElements = false;
                _repositionTimer.Start();
            }

            // A measurement that failed halfway holds only part of the taskbar, which would let the box run over
            // the icons it missed. Keep the last good position and look again soon with freshly found elements.
            if (measured is not { } layout)
            {
                if (++_failedMeasurements <= MaxMeasurementRetries)
                {
                    _refreshLayoutElements = true;
                    _repositionTimer.Start();
                }
                return;
            }

            _failedMeasurements = 0;

            // While the taskbar is auto-hidden or mid-reveal nothing on it is measurable. Keep the last
            // good position instead of collapsing onto the far-left corner.
            if (!layout.IsMeasurable)
                return;

            // Without the tray the box would run to the taskbar edge. The tray is only missing while Explorer is
            // still building the taskbar, and the taskbar events from finishing that measure again.
            if (!layout.HasTray)
                return;

            try
            {
                if (!TryGetVisibleTaskbarRect(taskbarHandle, out var taskbarRect))
                    return;

                if (CalculateBounds(taskbarHandle, taskbarRect, layout) is { } bounds)
                {
                    _animator?.MoveTo(bounds);
                    FollowTray();
                }
                else if (_animator?.Hide() == true)
                    Logger.Debug("Not enough free space on the taskbar; hiding the search box.");
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error updating position");
            }
        }

        /// <summary>
        /// Keeps the box against the tray as the tray grows or shrinks. The tray is a plain window whose
        /// position is known instantly, so this runs on every taskbar event rather than waiting for the
        /// full measurement, which still follows and confirms the position.
        /// </summary>
        private void FollowTray()
        {
            TaskbarWindowAlignment alignment = TaskbarWindowAlignmentHelper.ResolveEffectiveAlignment(
                _settings.TaskbarWindowAlignment,
                _windowsPolicy.IsTaskbarCenterAligned()
            );

            if (
                _animator?.Target is not { } box
                || _taskbarHandle == IntPtr.Zero
                || TaskbarLayoutProbe.GetNotificationAreaRect(_taskbarHandle) is not { } tray
                || !PInvoke.GetWindowRect((HWND)_taskbarHandle, out var taskbarRect)
                || taskbarRect.bottom - taskbarRect.top > taskbarRect.right - taskbarRect.left
                || alignment is TaskbarWindowAlignment.Left or TaskbarWindowAlignment.LeftOfIcons
            )
                return;

            int trayLeft = ToClient(_taskbarHandle, (int)Math.Round(tray.Left), 0).X;
            if (_lastTrayLeft is int previous && trayLeft != previous)
            {
                double dpiScale = NativeMethods.GetDpiForWindow(_taskbarHandle) / 96.0;
                int padding = (int)(HorizontalPaddingDip * dpiScale);
                int boxRight = box.Left + box.Width;
                bool againstTray =
                    alignment == TaskbarWindowAlignment.Right && Math.Abs(boxRight - (previous - padding)) <= 1;
                bool overlapsTray = boxRight > trayLeft - padding;
                if (againstTray || overlapsTray)
                {
                    int newRight = trayLeft - padding;
                    int newLeft;
                    int newWidth;

                    if (alignment == TaskbarWindowAlignment.RightOfIcons)
                    {
                        newLeft = box.Left;
                        newWidth = newRight - newLeft;
                    }
                    else
                    {
                        newLeft = newRight - box.Width;
                        newWidth = box.Width;

                        if (_lastGapLeft is { } minLeft && newLeft < minLeft)
                        {
                            newLeft = minLeft;
                            newWidth = newRight - minLeft;
                        }
                    }

                    int minWidth = CalculateIconButtonSize(taskbarRect.bottom - taskbarRect.top, dpiScale);
                    if (newWidth >= minWidth)
                    {
                        var moved = box with { Left = newLeft, Width = newWidth };
                        _animator.MoveTo(moved, overlapsTray ? TrayMoveDuration : null);
                    }
                }
            }
            _lastTrayLeft = trayLeft;
        }

        /// <summary>
        /// Fits the box into the free stretch of taskbar between the icon cluster and the nearest thing
        /// on the aligned side of it. Returns null when that gap is too narrow to be useful.
        /// </summary>
        private WidgetBounds? CalculateBounds(IntPtr taskbarHandle, RECT taskbarRect, TaskbarLayout layout)
        {
            _lastGapLeft = null;

            double dpiScale = NativeMethods.GetDpiForWindow(taskbarHandle) / 96.0;

            int taskbarWidth = taskbarRect.right - taskbarRect.left;
            int taskbarHeight = taskbarRect.bottom - taskbarRect.top;
            bool isVertical = taskbarHeight > taskbarWidth;

            if (isVertical)
                return CalculateBoundsVertical(taskbarHandle, taskbarRect, layout, dpiScale, taskbarWidth);

            return CalculateBoundsHorizontal(taskbarHandle, taskbarRect, layout, dpiScale, taskbarHeight);
        }

        private WidgetBounds? CalculateBoundsHorizontal(
            IntPtr taskbarHandle,
            RECT taskbarRect,
            TaskbarLayout layout,
            double dpiScale,
            int taskbarHeight
        )
        {
            TaskbarWindowAlignment alignment = TaskbarWindowAlignmentHelper.ResolveEffectiveAlignment(
                _settings.TaskbarWindowAlignment,
                _windowsPolicy.IsTaskbarCenterAligned()
            );
            bool isLeftOfCluster = alignment is TaskbarWindowAlignment.Left or TaskbarWindowAlignment.LeftOfIcons;

            // The gap runs from the cluster edge to the nearest obstacle beyond it, falling back to the
            // taskbar edge. An unmeasurable cluster widens it to the whole taskbar, which still lands the
            // box in the aligned corner because it is capped at its maximum width below.
            double gapStart;
            double gapEnd;

            if (isLeftOfCluster)
            {
                gapEnd = layout.IconCluster?.Left ?? taskbarRect.right;
                gapStart = layout.Obstacles.Select(o => o.Right).Where(x => x <= gapEnd).Append(taskbarRect.left).Max();
            }
            else
            {
                gapStart = layout.IconCluster?.Right ?? taskbarRect.left;
                gapEnd = layout.Obstacles.Select(o => o.Left).Where(x => x >= gapStart).Append(taskbarRect.right).Min();
            }

            int padding = (int)(HorizontalPaddingDip * dpiScale);
            var (gapLeft, gapRight) = ProjectSpan(taskbarHandle, gapStart, gapEnd, padding, isVertical: false);
            int available = gapRight - gapLeft;

            int width;
            int height;

            if (available < (int)(MinSearchBoxWidthDip * dpiScale))
            {
                int iconSize = CalculateIconButtonSize(taskbarHeight, dpiScale);
                if (available < iconSize)
                    return null;

                width = iconSize;
                height = iconSize;
            }
            else
            {
                width = Math.Min(available, (int)(MaxSearchBoxWidthDip * dpiScale));
                height = CalculateSearchBoxHeight(taskbarHeight, dpiScale);
            }

            if (!isLeftOfCluster)
                _lastGapLeft = gapLeft;

            int x = alignment switch
            {
                TaskbarWindowAlignment.Left or TaskbarWindowAlignment.RightOfIcons => gapLeft,
                _ => gapRight - width,
            };

            return new WidgetBounds(x, (taskbarHeight - height) / 2, width, height);
        }

        private WidgetBounds? CalculateBoundsVertical(
            IntPtr taskbarHandle,
            RECT taskbarRect,
            TaskbarLayout layout,
            double dpiScale,
            int taskbarWidth
        )
        {
            int padding = (int)(HorizontalPaddingDip * dpiScale);
            int buttonSize = CalculateIconButtonSize(taskbarWidth, dpiScale);

            TaskbarWindowAlignment alignment = TaskbarWindowAlignmentHelper.ResolveEffectiveAlignment(
                _settings.TaskbarWindowAlignment,
                _windowsPolicy.IsTaskbarCenterAligned()
            );
            bool alignTop = alignment is TaskbarWindowAlignment.Left or TaskbarWindowAlignment.LeftOfIcons;

            double gapStart;
            double gapEnd;
            bool inTopGap = false;

            if (
                alignTop
                && layout.IconCluster is { } cluster
                && cluster.Top - taskbarRect.top >= buttonSize + 2 * padding
            )
            {
                gapEnd = cluster.Top;
                gapStart = layout.Obstacles.Select(o => o.Bottom).Where(y => y <= gapEnd).Append(taskbarRect.top).Max();
                inTopGap = true;
            }
            else
            {
                gapStart = layout.IconCluster?.Bottom ?? taskbarRect.top;
                gapEnd = layout.Obstacles.Select(o => o.Top).Where(y => y >= gapStart).Append(taskbarRect.bottom).Min();
            }

            var (gapTop, gapBottom) = ProjectSpan(taskbarHandle, gapStart, gapEnd, padding, isVertical: true);
            int available = gapBottom - gapTop;

            if (available < buttonSize && inTopGap && layout.IconCluster is not null)
            {
                gapStart = layout.IconCluster.Value.Bottom;
                gapEnd = layout.Obstacles.Select(o => o.Top).Where(y => y >= gapStart).Append(taskbarRect.bottom).Min();
                (gapTop, gapBottom) = ProjectSpan(taskbarHandle, gapStart, gapEnd, padding, isVertical: true);
                available = gapBottom - gapTop;
                inTopGap = false;
            }

            if (available < buttonSize)
                return null;

            int width = buttonSize;
            int height = Math.Min(available, buttonSize);
            int x = (taskbarWidth - width) / 2;
            int y = inTopGap
                ? (alignment == TaskbarWindowAlignment.Left ? gapTop : gapBottom - height)
                : (
                    alignment is TaskbarWindowAlignment.RightOfIcons or TaskbarWindowAlignment.LeftOfIcons
                        ? gapTop
                        : gapBottom - height
                );
            return new WidgetBounds(x, y, width, height);
        }

        private static (int Start, int End) ProjectSpan(
            IntPtr taskbarHandle,
            double screenStart,
            double screenEnd,
            int padding,
            bool isVertical
        )
        {
            int startClient = isVertical
                ? ToClient(taskbarHandle, 0, (int)Math.Round(screenStart)).Y
                : ToClient(taskbarHandle, (int)Math.Round(screenStart), 0).X;
            int endClient = isVertical
                ? ToClient(taskbarHandle, 0, (int)Math.Round(screenEnd)).Y
                : ToClient(taskbarHandle, (int)Math.Round(screenEnd), 0).X;

            int spanStart = Math.Min(startClient, endClient) + padding;
            int spanEnd = Math.Max(startClient, endClient) - padding;
            return (spanStart, spanEnd);
        }

        private static System.Drawing.Point ToClient(IntPtr taskbarHandle, int screenX, int screenY)
        {
            var pt = new System.Drawing.Point(screenX, screenY);
            PInvoke.ScreenToClient((HWND)taskbarHandle, ref pt);
            return pt;
        }

        private static int CalculateSearchBoxHeight(int taskbarHeight, double dpiScale)
        {
            int margin = (int)(SearchBoxVerticalMarginFraction * taskbarHeight);
            int minHeight = (int)(MinWidgetHeightAbsoluteDip * dpiScale);
            return Math.Max(taskbarHeight - 2 * margin, minHeight);
        }

        private static int CalculateIconButtonSize(int taskbarThickness, double dpiScale)
        {
            int margin = (int)Math.Round(IconButtonMarginFraction * taskbarThickness);
            int minSize = (int)(MinWidgetHeightAbsoluteDip * dpiScale);
            int maxSize = (int)(MaxWidgetHeightDip * dpiScale);
            return Math.Clamp(taskbarThickness - 2 * margin, minSize, maxSize);
        }

        private static bool TryGetVisibleTaskbarRect(IntPtr taskbarHandle, out RECT taskbarRect)
        {
            if (!PInvoke.GetWindowRect((HWND)taskbarHandle, out taskbarRect))
                return false;

            int taskbarWidth = taskbarRect.right - taskbarRect.left;
            int taskbarHeight = taskbarRect.bottom - taskbarRect.top;
            if (taskbarWidth <= 0 || taskbarHeight <= 0)
                return false;

            if (!NativeMethods.IsTaskbarAutoHiding())
                return true;

            var monitor = PInvoke.MonitorFromWindow((HWND)taskbarHandle, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
            var monitorInfo = new MONITORINFO
            {
                cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>(),
            };
            if (!PInvoke.GetMonitorInfo(monitor, ref monitorInfo))
                return true;

            var mon = monitorInfo.rcMonitor;
            int visibleWidth = Math.Max(
                0,
                Math.Min(taskbarRect.right, mon.right) - Math.Max(taskbarRect.left, mon.left)
            );
            int visibleHeight = Math.Max(
                0,
                Math.Min(taskbarRect.bottom, mon.bottom) - Math.Max(taskbarRect.top, mon.top)
            );

            double dpiScale = NativeMethods.GetDpiForWindow(taskbarHandle) / 96.0;
            int tolerance = (int)Math.Ceiling(2 * dpiScale);

            bool isVertical = taskbarHeight > taskbarWidth;
            return isVertical ? visibleWidth >= taskbarWidth - tolerance : visibleHeight >= taskbarHeight - tolerance;
        }
    }
}
