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
using PixelSize = System.Drawing.Size;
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
        private Rectangle? _popupArea;
        private Size _minimumSize;
        private readonly ISettings _settings;
        private readonly WindowsPolicy _windowsPolicy;

        public SearchWindowPlacement(ISettings settings, WindowsPolicy windowsPolicy)
        {
            _settings = settings;
            _windowsPolicy = windowsPolicy;
        }

        protected override void OnAttached()
        {
            _minimumSize = new Size(AssociatedObject.MinWidth, AssociatedObject.MinHeight);
            AssociatedObject.Showing += OnShowing;
            AssociatedObject.Hiding += OnHiding;
            AssociatedObject.DpiChanged += OnDpiChanged;
        }

        protected override void OnDetaching()
        {
            AssociatedObject.Showing -= OnShowing;
            AssociatedObject.Hiding -= OnHiding;
            AssociatedObject.DpiChanged -= OnDpiChanged;
            _popupArea = null;
            AssociatedObject.MinWidth = _minimumSize.Width;
            AssociatedObject.MinHeight = _minimumSize.Height;
        }

        private void OnHiding(object? sender, EventArgs e)
        {
            _popupArea = null;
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

            int margin = GetMargin();
            Rectangle area = GetPopupArea(screen, taskbar, margin);
            _popupArea = area;
            PixelSize size = FitWindowSize(area);
            var position = useTaskbar
                ? CalculatePositionFromTaskbar(area, size, taskbar.Edge)
                : CalculatePositionFromTarget(placementTargetRect, area, size, taskbar.Edge, margin);

            AssociatedObject.AnimateShow(
                position.X / _pixelsPerDip,
                position.Y / _pixelsPerDip,
                size.Width / _pixelsPerDip,
                size.Height / _pixelsPerDip,
                _taskbarEdge
            );

            // WPF only pushes Width/Height to the handle when they change, converted with the scale the window
            // last rendered at - both wrong after a scaling change. Enforce the physical size directly.
            ApplyWindowSize(size);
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
            if (_popupArea is not { } previousArea || !AssociatedObject.IsVisible)
                return;

            var hwnd = new WindowInteropHelper(AssociatedObject).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            // The transition has completed, so the window's own DPI is trustworthy again.
            uint dpi = PInvoke.GetDpiForWindow((HWND)hwnd);
            if (dpi == 0)
                return;

            double previousScale = _pixelsPerDip;
            _pixelsPerDip = dpi / 96.0;
            Screen screen = Screen.FromHandle(hwnd);
            TaskbarLocation taskbar = FindDockedTaskBar(screen);
            Rectangle area = GetPopupArea(screen, taskbar, GetMargin());
            _popupArea = area;
            _taskbarEdge = taskbar.Edge;
            PixelSize size = FitWindowSize(area);

            // The expected DPI transition is part of opening the window. Keep its positioning animation.
            if (
                (area != previousArea || _pixelsPerDip != previousScale)
                && PInvoke.GetWindowRect((HWND)hwnd, out RECT rect)
            )
            {
                Point position = ClampPosition(new Point(rect.left, rect.top), area, size);
                AssociatedObject.BeginAnimation(Window.LeftProperty, null);
                AssociatedObject.BeginAnimation(Window.TopProperty, null);
                AssociatedObject.Left = position.X / _pixelsPerDip;
                AssociatedObject.Top = position.Y / _pixelsPerDip;
            }

            ApplyWindowSize(size);
        }

        /// <summary>
        /// Writes the intended size to both places WPF fails to keep in step across DPI transitions:
        /// the Width/Height properties (which WPF may have rewritten from a stale handle size) and the
        /// handle itself (which WPF never resizes once Width/Height stop changing).
        /// </summary>
        private void ApplyWindowSize(PixelSize size)
        {
            AssociatedObject.Width = size.Width / _pixelsPerDip;
            AssociatedObject.Height = size.Height / _pixelsPerDip;

            var hwnd = new WindowInteropHelper(AssociatedObject).Handle;
            if (hwnd == IntPtr.Zero || !PInvoke.GetWindowRect((HWND)hwnd, out var rect))
                return;

            if (rect.right - rect.left == size.Width && rect.bottom - rect.top == size.Height)
                return;

            PInvoke.SetWindowPos(
                (HWND)hwnd,
                HWND.Null,
                0,
                0,
                size.Width,
                size.Height,
                SET_WINDOW_POS_FLAGS.SWP_NOMOVE
                    | SET_WINDOW_POS_FLAGS.SWP_NOZORDER
                    | SET_WINDOW_POS_FLAGS.SWP_NOOWNERZORDER
                    | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
            );
        }

        private Point CalculatePositionFromTarget(RECT target, Rectangle area, PixelSize size, Edge edge, int margin)
        {
            int x =
                AssociatedObject.FlowDirection == FlowDirection.RightToLeft ? target.right - size.Width : target.left;
            Point position = edge switch
            {
                Edge.Top => new Point(x, target.bottom + margin),
                Edge.Bottom => new Point(x, target.top - margin - size.Height),
                Edge.Left => new Point(target.right + margin, target.top),
                _ => new Point(target.left - margin - size.Width, target.top),
            };
            return ClampPosition(position, area, size);
        }

        private Point CalculatePositionFromTaskbar(Rectangle area, PixelSize size, Edge edge)
        {
            int right = area.Right - size.Width;
            int bottom = area.Bottom - size.Height;
            bool centered = _windowsPolicy.IsTaskbarCenterAligned();
            int x =
                centered ? area.Left + (area.Width - size.Width) / 2
                : AssociatedObject.FlowDirection == FlowDirection.RightToLeft ? right
                : area.Left;
            int y = centered ? area.Top + (area.Height - size.Height) / 2 : area.Top;
            return edge switch
            {
                Edge.Top => new Point(x, area.Top),
                Edge.Bottom => new Point(x, bottom),
                Edge.Left => new Point(area.Left, y),
                _ => new Point(right, y),
            };
        }

        private static Point ClampPosition(Point position, Rectangle area, PixelSize size) =>
            new(
                Math.Clamp(position.X, area.Left, area.Right - size.Width),
                Math.Clamp(position.Y, area.Top, area.Bottom - size.Height)
            );

        private static Rectangle GetPopupArea(Screen screen, TaskbarLocation taskbar, int margin)
        {
            Rectangle workingArea = screen.WorkingArea;
            if (workingArea.Width <= 0 || workingArea.Height <= 0)
                workingArea = screen.Bounds;

            // WorkingArea usually excludes the taskbar already. Intersect with its edge instead of subtracting twice.
            Rectangle area = Rectangle.FromLTRB(
                taskbar.Edge == Edge.Left ? Math.Max(workingArea.Left, taskbar.Position.Right) : workingArea.Left,
                taskbar.Edge == Edge.Top ? Math.Max(workingArea.Top, taskbar.Position.Bottom) : workingArea.Top,
                taskbar.Edge == Edge.Right ? Math.Min(workingArea.Right, taskbar.Position.Left) : workingArea.Right,
                taskbar.Edge == Edge.Bottom ? Math.Min(workingArea.Bottom, taskbar.Position.Top) : workingArea.Bottom
            );
            if (area.Width <= 0 || area.Height <= 0)
                area = workingArea;

            int insetX = Math.Min(margin, (area.Width - 1) / 2);
            int insetY = Math.Min(margin, (area.Height - 1) / 2);
            return Rectangle.Inflate(area, -insetX, -insetY);
        }

        private PixelSize FitWindowSize(Rectangle area)
        {
            double width = Math.Max(_settings.PopupWidth, _minimumSize.Width);
            double height = Math.Max(_settings.PopupHeight, _minimumSize.Height);
            PixelSize size = new(
                (int)Math.Min(area.Width, Math.Round(width * _pixelsPerDip)),
                (int)Math.Min(area.Height, Math.Round(height * _pixelsPerDip))
            );

            // A WPF minimum larger than the available space would override the fitted size.
            AssociatedObject.MinWidth = Math.Min(_minimumSize.Width, area.Width / _pixelsPerDip);
            AssociatedObject.MinHeight = Math.Min(_minimumSize.Height, area.Height / _pixelsPerDip);
            return size;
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
