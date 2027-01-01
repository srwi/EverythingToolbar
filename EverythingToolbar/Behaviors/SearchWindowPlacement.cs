using System;
using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Xaml.Behaviors;
using NLog;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;
using DpiChangedEventArgs = System.Windows.DpiChangedEventArgs;
using FlowDirection = System.Windows.FlowDirection;
using Point = System.Drawing.Point;
using Size = System.Windows.Size;

namespace EverythingToolbar.Behaviors
{
    public class SearchWindowPlacement : Behavior<SearchWindow>
    {
        private static readonly ILogger Logger = ToolbarLogger.GetLogger<SearchWindowPlacement>();

        public FrameworkElement? PlacementTarget { get; set; }

        private double _pixelsPerDip = 1.0;
        private Edge _taskbarEdge = Edge.Bottom;
        private readonly ISettings _settings;
        private readonly WindowsPolicy _windowsPolicy;

        public SearchWindowPlacement(ISettings settings, WindowsPolicy windowsPolicy)
        {
            _settings = settings;
            _windowsPolicy = windowsPolicy;
        }

        protected override void OnAttached()
        {
            AssociatedObject.Showing += OnShowing;
            AssociatedObject.Hiding += OnHiding;
            AssociatedObject.DpiChanged += OnDpiChanged;
        }

        protected override void OnDetaching()
        {
            AssociatedObject.Showing -= OnShowing;
            AssociatedObject.Hiding -= OnHiding;
            AssociatedObject.DpiChanged -= OnDpiChanged;
        }

        private void OnHiding(object? sender, EventArgs e)
        {
            AssociatedObject.AnimateHide(_taskbarEdge);
        }

        private void OnShowing(object? sender, ShowingEventArgs e)
        {
            bool useTaskbar = e.Placement == SearchWindowPlacementMode.CursorMonitor || PlacementTarget == null;

            RECT placementTargetRect = default;
            if (!useTaskbar && !TryGetPlacementTargetRect(out placementTargetRect))
            {
                Logger.Error("Failed to get PlacementTarget bounds. Falling back to cursor placement.");
                useTaskbar = true;
            }

            // Everything below works in physical pixels, so the scale has to come from the monitor the
            // window is about to appear on, not from the placement target pinned to the primary taskbar.
            Screen screen;
            if (!useTaskbar)
                screen = Screen.FromPoint(new Point(placementTargetRect.left, placementTargetRect.top));
            else if (PlacementTarget == null && e.Placement == SearchWindowPlacementMode.PreferPrimaryMonitor)
                screen = Screen.PrimaryScreen ?? Screen.FromPoint(Cursor.Position);
            else
                screen = Screen.FromPoint(Cursor.Position);

            _pixelsPerDip = GetPixelsPerDip(screen);

            var taskbar = FindDockedTaskBar(screen);
            _taskbarEdge = taskbar.Edge;

            EnsureWindowDpiTransition(screen, taskbar);

            var position = useTaskbar
                ? CalculatePositionFromTaskbar(screen, taskbar)
                : CalculatePositionFromTarget(placementTargetRect, screen, taskbar);

            var size = GetTargetWindowSizeDip();

            AssociatedObject.AnimateShow(
                position.X / _pixelsPerDip,
                position.Y / _pixelsPerDip,
                size.Width,
                size.Height,
                _taskbarEdge
            );

            // WPF only pushes Width/Height to the handle when they change, converted with the scale the window
            // last rendered at - both wrong after a scaling change. Enforce the physical size directly.
            ApplyWindowSize();
        }

        /// <summary>
        /// Windows only transitions a window to a monitor's DPI while its rect overlaps that monitor and the
        /// window is not hidden, so a window parked off-screen keeps the DPI of the monitor it was last shown
        /// on. Left alone, the transition would happen mid show animation, where WPF's WM_DPICHANGED handling
        /// visibly rescales the window. Instead, hop the still-parked window onto a few pixels behind the
        /// target monitor's docked taskbar - overlapping no other monitor - which delivers the transition
        /// before the window can be seen.
        /// </summary>
        private void EnsureWindowDpiTransition(Screen screen, TaskbarLocation taskbar)
        {
            var hwnd = new WindowInteropHelper(AssociatedObject).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            if (PInvoke.GetDpiForWindow((HWND)hwnd) == (uint)Math.Round(_pixelsPerDip * 96))
                return;

            var bounds = screen.Bounds;
            var (x, y) = taskbar.Edge switch
            {
                Edge.Top => (bounds.Left, bounds.Top),
                Edge.Left => (bounds.Left, bounds.Top),
                Edge.Right => (bounds.Right - 8, bounds.Top),
                _ => (bounds.Left, bounds.Bottom - 8),
            };

            PInvoke.SetWindowPos(
                (HWND)hwnd,
                HWND.Null,
                x,
                y,
                0,
                0,
                SET_WINDOW_POS_FLAGS.SWP_NOSIZE
                    | SET_WINDOW_POS_FLAGS.SWP_NOZORDER
                    | SET_WINDOW_POS_FLAGS.SWP_NOOWNERZORDER
                    | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
            );
        }

        private void OnDpiChanged(object? sender, DpiChangedEventArgs e)
        {
            // WPF's own WM_DPICHANGED handling runs after this event and may resize the window or rewrite
            // Width/Height from a stale handle size, so repair its results once it is done. This also covers
            // scaling changes while the popup is open and transitions Windows delivers late or not at all.
            AssociatedObject.Dispatcher.BeginInvoke(DispatcherPriority.Background, ReconcileAfterDpiChange);
        }

        private void ReconcileAfterDpiChange()
        {
            var hwnd = new WindowInteropHelper(AssociatedObject).Handle;
            if (!AssociatedObject.IsVisible || hwnd == IntPtr.Zero)
                return;

            // The transition has completed, so the window's own DPI is trustworthy again.
            _pixelsPerDip = PInvoke.GetDpiForWindow((HWND)hwnd) / 96.0;
            ApplyWindowSize();
        }

        /// <summary>
        /// Writes the intended size to both places WPF fails to keep in step across DPI transitions:
        /// the Width/Height properties (which WPF may have rewritten from a stale handle size) and the
        /// handle itself (which WPF never resizes once Width/Height stop changing).
        /// </summary>
        private void ApplyWindowSize()
        {
            var size = GetTargetWindowSizeDip();
            AssociatedObject.Width = size.Width;
            AssociatedObject.Height = size.Height;

            var hwnd = new WindowInteropHelper(AssociatedObject).Handle;
            if (hwnd == IntPtr.Zero || !PInvoke.GetWindowRect((HWND)hwnd, out var rect))
                return;

            var width = (int)Math.Round(size.Width * _pixelsPerDip);
            var height = (int)Math.Round(size.Height * _pixelsPerDip);

            if (Math.Abs(rect.right - rect.left - width) <= 1 && Math.Abs(rect.bottom - rect.top - height) <= 1)
                return;

            PInvoke.SetWindowPos(
                (HWND)hwnd,
                HWND.Null,
                0,
                0,
                width,
                height,
                SET_WINDOW_POS_FLAGS.SWP_NOMOVE
                    | SET_WINDOW_POS_FLAGS.SWP_NOZORDER
                    | SET_WINDOW_POS_FLAGS.SWP_NOOWNERZORDER
                    | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
            );
        }

        private Point CalculatePositionFromTarget(RECT nativeRect, Screen screen, TaskbarLocation taskbar)
        {
            var workingArea = screen.WorkingArea;
            var (width, height) = GetTargetWindowSize();
            var margin = GetMargin();

            switch (taskbar.Edge)
            {
                case Edge.Top:
                {
                    var topDockPos = Math.Max(workingArea.Top, taskbar.Position.Bottom);
                    var top = Math.Max(nativeRect.bottom + margin, topDockPos + margin);

                    return new Point(
                        GetTargetHorizontalPosition(nativeRect, workingArea, width, margin),
                        Math.Max(topDockPos + margin, Math.Min(workingArea.Bottom - margin - height, top))
                    );
                }
                case Edge.Bottom:
                {
                    var bottomDockPos = Math.Min(workingArea.Bottom, taskbar.Position.Top);
                    var bottom = Math.Min(nativeRect.top - margin, bottomDockPos - margin);

                    return new Point(
                        GetTargetHorizontalPosition(nativeRect, workingArea, width, margin),
                        Math.Max(workingArea.Top + margin, bottom - height)
                    );
                }
                case Edge.Left:
                case Edge.Right:
                {
                    var bottom = Math.Min(nativeRect.top + height, workingArea.Bottom - margin);
                    var y = Math.Max(workingArea.Top + margin, bottom - height);

                    if (taskbar.Edge == Edge.Left)
                    {
                        var leftDockPos = Math.Max(workingArea.Left, taskbar.Position.Right);
                        var left = Math.Max(nativeRect.right + margin, leftDockPos + margin);
                        return new Point(
                            Math.Max(leftDockPos + margin, Math.Min(workingArea.Right - margin - width, left)),
                            y
                        );
                    }

                    var rightDockPos = Math.Min(workingArea.Right, taskbar.Position.Left);
                    var right = Math.Min(nativeRect.left - margin, rightDockPos - margin);
                    return new Point(Math.Max(workingArea.Left + margin, right - width), y);
                }
                default:
                    return new Point();
            }
        }

        private int GetTargetHorizontalPosition(RECT nativeRect, Rectangle workingArea, int width, int margin)
        {
            if (AssociatedObject.FlowDirection == FlowDirection.RightToLeft)
            {
                var left = Math.Max(nativeRect.right - width, workingArea.Left + margin);
                var right = Math.Min(workingArea.Right - margin, left + width);
                return Math.Max(workingArea.Left + margin, right - width);
            }

            var clampRight = Math.Min(nativeRect.left + width, workingArea.Right - margin);
            return Math.Max(workingArea.Left + margin, clampRight - width);
        }

        private Point CalculatePositionFromTaskbar(Screen screen, TaskbarLocation taskbar)
        {
            var (width, height) = GetTargetWindowSize();
            var margin = GetMargin();
            var workingArea = screen.WorkingArea;

            switch (taskbar.Edge)
            {
                case Edge.Top:
                    return new Point(
                        GetHorizontalPosition(workingArea, width, margin),
                        taskbar.Position.Bottom + margin
                    );
                case Edge.Bottom:
                    return new Point(
                        GetHorizontalPosition(workingArea, width, margin),
                        Math.Max(workingArea.Top + margin, taskbar.Position.Y - margin - height)
                    );
                case Edge.Left:
                    return new Point(taskbar.Position.Right + margin, GetVerticalPosition(workingArea, height, margin));
                default:
                    return new Point(
                        Math.Max(taskbar.Position.Left - margin - width, workingArea.Left + margin),
                        GetVerticalPosition(workingArea, height, margin)
                    );
            }
        }

        private Size GetTargetWindowSizeDip()
        {
            return new Size(
                Math.Max(_settings.PopupWidth, AssociatedObject.MinWidth),
                Math.Max(_settings.PopupHeight, AssociatedObject.MinHeight)
            );
        }

        private (int Width, int Height) GetTargetWindowSize()
        {
            var size = GetTargetWindowSizeDip();
            return ((int)(size.Width * _pixelsPerDip), (int)(size.Height * _pixelsPerDip));
        }

        private int GetHorizontalPosition(Rectangle workingArea, int width, int margin)
        {
            if (_windowsPolicy.IsTaskbarCenterAligned())
                return Math.Max(workingArea.Left + margin, workingArea.Left + (workingArea.Width - width) / 2);

            if (AssociatedObject.FlowDirection == FlowDirection.RightToLeft)
                return Math.Max(workingArea.Right - margin - width, workingArea.Left + margin);

            return workingArea.Left + margin;
        }

        private int GetVerticalPosition(Rectangle workingArea, int height, int margin)
        {
            if (_windowsPolicy.IsTaskbarCenterAligned())
                return Math.Max(workingArea.Top + margin, workingArea.Top + (workingArea.Height - height) / 2);

            return workingArea.Top + margin;
        }

        private TaskbarLocation FindDockedTaskBar(Screen screen)
        {
            var hwnd = FindTaskbarHwndForScreen(screen);
            if (hwnd.IsNull || !PInvoke.GetWindowRect(hwnd, out var rect))
                return CreateTaskbarLocation(screen, Edge.Bottom, 0);

            int width = rect.right - rect.left;
            int height = rect.bottom - rect.top;
            if (width <= 0 || height <= 0)
                return CreateTaskbarLocation(screen, Edge.Bottom, 0);

            var bounds = screen.Bounds;

            if (width >= height)
            {
                int centerY = (rect.top + rect.bottom) / 2;
                var edge = centerY < bounds.Top + bounds.Height / 2 ? Edge.Top : Edge.Bottom;
                return CreateTaskbarLocation(screen, edge, height);
            }
            else
            {
                int centerX = (rect.left + rect.right) / 2;
                var edge = centerX < bounds.Left + bounds.Width / 2 ? Edge.Left : Edge.Right;
                return CreateTaskbarLocation(screen, edge, width);
            }
        }

        private static HWND FindTaskbarHwndForScreen(Screen screen)
        {
            if (screen.Primary)
                return (HWND)NativeMethods.FindTaskbarHandle();

            var targetMonitor = PInvoke.MonitorFromPoint(
                new Point(screen.Bounds.Left, screen.Bounds.Top),
                MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST
            );

            IntPtr hwnd = IntPtr.Zero;
            while (
                (hwnd = NativeMethods.FindWindowEx(IntPtr.Zero, hwnd, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero
            )
            {
                if (PInvoke.MonitorFromWindow((HWND)hwnd, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST) == targetMonitor)
                    return (HWND)hwnd;
            }

            return HWND.Null;
        }

        private static TaskbarLocation CreateTaskbarLocation(Screen screen, Edge edge, int thickness)
        {
            var bounds = screen.Bounds;
            return new TaskbarLocation
            {
                Position = edge switch
                {
                    Edge.Left => new Rectangle(bounds.Left, bounds.Top, thickness, bounds.Height),
                    Edge.Right => new Rectangle(bounds.Right - thickness, bounds.Top, thickness, bounds.Height),
                    Edge.Top => new Rectangle(bounds.Left, bounds.Top, bounds.Width, thickness),
                    _ => new Rectangle(bounds.Left, bounds.Bottom - thickness, bounds.Width, thickness),
                },
                Edge = edge,
            };
        }

        private bool TryGetPlacementTargetRect(out RECT rect)
        {
            rect = default;

            if (
                PlacementTarget == null
                || PresentationSource.FromVisual(PlacementTarget) as HwndSource is not { } hwndSource
            )
            {
                return false;
            }

            if (!PInvoke.GetWindowRect((HWND)hwndSource.Handle, out rect))
                return false;

            return rect.right > rect.left && rect.bottom > rect.top;
        }

        private double GetPixelsPerDip(Screen screen)
        {
            // Deliberately not GetDpiForWindow: the window may still sit on the monitor it was last shown on.
            var monitor = PInvoke.MonitorFromPoint(
                new Point(screen.Bounds.Left, screen.Bounds.Top),
                MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST
            );

            if (PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dpiX, out _).Succeeded)
                return dpiX / 96.0;

            Logger.Error("Failed to get display scaling factor. This may result in incorrect window placement.");
            return 1.0;
        }

        private int GetMargin()
        {
            var marginDip = _windowsPolicy.GetEffectiveWindowsVersion() >= WindowsVersion.Windows11 ? 12 : 0;
            return (int)Math.Round(marginDip * _pixelsPerDip);
        }

        private struct TaskbarLocation
        {
            public Rectangle Position;
            public Edge Edge;
        }
    }
}
