using System;
using System.Drawing;

// The non-Windows test target links the same PopupLayout without loading the desktop framework.
#if WINDOWS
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
using Size = System.Drawing.Size;
#endif

namespace EverythingToolbar.Behaviors
{
#if WINDOWS
    public class SearchWindowPlacement : Behavior<SearchWindow>
    {
        private static readonly ILogger Logger = ToolbarLogger.GetLogger<SearchWindowPlacement>();

        public FrameworkElement? PlacementTarget { get; set; }

        private double _pixelsPerDip = 1.0;
        private PopupLayout _layout;
        private System.Windows.Size _minimumSize;
        private readonly ISettings _settings;
        private readonly WindowsPolicy _windowsPolicy;

        public SearchWindowPlacement(ISettings settings, WindowsPolicy windowsPolicy)
        {
            _settings = settings;
            _windowsPolicy = windowsPolicy;
        }

        protected override void OnAttached()
        {
            _minimumSize = new System.Windows.Size(AssociatedObject.MinWidth, AssociatedObject.MinHeight);
            AssociatedObject.Showing += OnShowing;
            AssociatedObject.Hiding += OnHiding;
            AssociatedObject.DpiChanged += OnDpiChanged;
        }

        protected override void OnDetaching()
        {
            AssociatedObject.Showing -= OnShowing;
            AssociatedObject.Hiding -= OnHiding;
            AssociatedObject.DpiChanged -= OnDpiChanged;
            AssociatedObject.MinWidth = _minimumSize.Width;
            AssociatedObject.MinHeight = _minimumSize.Height;
        }

        private void OnHiding(object? sender, EventArgs e)
        {
            AssociatedObject.AnimateHide(_layout.Edge);
        }

        private void OnShowing(object? sender, ShowingEventArgs e)
        {
            var atCursor = e.AtCursor;
            Rectangle? target = null;
            if (!atCursor && PlacementTarget != null)
            {
                if (TryGetPlacementTargetRect(out var rect))
                    target = Rectangle.FromLTRB(rect.left, rect.top, rect.right, rect.bottom);
                else
                {
                    Logger.Error("Failed to get PlacementTarget bounds. Falling back to cursor placement.");
                    atCursor = true;
                }
            }

            var screen = PopupLayout.SelectScreen(
                atCursor,
                e.FromHotkey,
                _settings.IsPrimaryMonitorOnHotkey,
                target.HasValue ? Screen.FromPoint(target.Value.Location) : null,
                () => Screen.PrimaryScreen,
                () => Screen.FromPoint(Cursor.Position)
            );
            _pixelsPerDip = GetPixelsPerDip(screen);

            var taskbar = FindDockedTaskBar(screen);
            _layout = new PopupLayout(screen.WorkingArea, taskbar.Position, taskbar.Edge, GetMargin());
            var size = PrepareWindowSize();
            var position = _layout.GetPosition(
                size,
                target,
                !target.HasValue && _windowsPolicy.IsTaskbarCenterAligned(),
                AssociatedObject.FlowDirection == FlowDirection.RightToLeft
            );

            EnsureWindowDpiTransition(screen, taskbar);

            AssociatedObject.AnimateShow(
                position.X / _pixelsPerDip,
                position.Y / _pixelsPerDip,
                size.Width / _pixelsPerDip,
                size.Height / _pixelsPerDip,
                _layout.Edge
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
            var hwnd = new WindowInteropHelper(AssociatedObject).Handle;
            if (!AssociatedObject.IsVisible || hwnd == IntPtr.Zero)
                return;

            // The transition has completed, so the window's own DPI is trustworthy again.
            var dpi = PInvoke.GetDpiForWindow((HWND)hwnd);
            if (dpi == 0)
                return;

            _pixelsPerDip = dpi / 96.0;
            ApplyWindowSize(PrepareWindowSize());
        }

        private Size PrepareWindowSize()
        {
            var size = _layout.FitSize(
                Math.Max(_settings.PopupWidth, _minimumSize.Width),
                Math.Max(_settings.PopupHeight, _minimumSize.Height),
                _pixelsPerDip
            );

            // WPF's minimum wins over Width/Height. Relax it only while this monitor is too small.
            AssociatedObject.MinWidth = Math.Min(_minimumSize.Width, size.Width / _pixelsPerDip);
            AssociatedObject.MinHeight = Math.Min(_minimumSize.Height, size.Height / _pixelsPerDip);
            return size;
        }

        /// <summary>
        /// Writes the intended size to both places WPF fails to keep in step across DPI transitions:
        /// the Width/Height properties (which WPF may have rewritten from a stale handle size) and the
        /// handle itself (which WPF never resizes once Width/Height stop changing).
        /// </summary>
        private void ApplyWindowSize(Size size)
        {
            AssociatedObject.Width = size.Width / _pixelsPerDip;
            AssociatedObject.Height = size.Height / _pixelsPerDip;

            var hwnd = new WindowInteropHelper(AssociatedObject).Handle;
            if (hwnd == IntPtr.Zero || !PInvoke.GetWindowRect((HWND)hwnd, out var rect))
                return;

            if (
                Math.Abs(rect.right - rect.left - size.Width) <= 1
                && Math.Abs(rect.bottom - rect.top - size.Height) <= 1
            )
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

            if (
                PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dpiX, out _).Succeeded
                && dpiX > 0
            )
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
#endif

    // Keep the monitor decision and physical-pixel geometry independent of WPF and live displays.
    internal readonly struct PopupLayout
    {
        private readonly Rectangle _area;
        private readonly int _margin;
        public Edge Edge { get; }

        public static T SelectScreen<T>(
            bool atCursor,
            bool fromHotkey,
            bool preferPrimary,
            T? toolbar,
            Func<T?> primary,
            Func<T> cursor
        )
            where T : class
        {
            if (atCursor)
                return cursor();
            if (toolbar != null)
                return toolbar;

            return (fromHotkey && preferPrimary ? primary() : null) ?? cursor();
        }

        public PopupLayout(Rectangle workingArea, Rectangle taskbar, Edge edge, int margin)
        {
            Edge = edge;
            _margin = margin;

            // WorkingArea can already exclude the bar, or reserve even more space for another app.
            var left = edge == Edge.Left ? Math.Max(workingArea.Left, taskbar.Right) : workingArea.Left;
            var top = edge == Edge.Top ? Math.Max(workingArea.Top, taskbar.Bottom) : workingArea.Top;
            var right = edge == Edge.Right ? Math.Min(workingArea.Right, taskbar.Left) : workingArea.Right;
            var bottom = edge == Edge.Bottom ? Math.Min(workingArea.Bottom, taskbar.Top) : workingArea.Bottom;
            var area = right > left && bottom > top ? Rectangle.FromLTRB(left, top, right, bottom) : workingArea;
            var insetX = Math.Min(margin, (area.Width - 1) / 2);
            var insetY = Math.Min(margin, (area.Height - 1) / 2);
            _area = Rectangle.Inflate(area, -insetX, -insetY);
        }

        public Size FitSize(double widthDip, double heightDip, double pixelsPerDip) =>
            new(
                (int)Math.Min(_area.Width, Math.Round(widthDip * pixelsPerDip)),
                (int)Math.Min(_area.Height, Math.Round(heightDip * pixelsPerDip))
            );

        public Point GetPosition(Size size, Rectangle? target, bool centerAligned, bool rightToLeft)
        {
            var right = _area.Right - size.Width;
            var bottom = _area.Bottom - size.Height;
            int x;
            int y;
            if (Edge is Edge.Top or Edge.Bottom)
            {
                if (target is { } box)
                {
                    x = rightToLeft ? box.Right - size.Width : box.Left;
                    y = Edge == Edge.Top ? box.Bottom + _margin : box.Top - _margin - size.Height;
                }
                else
                {
                    x = rightToLeft ? right : _area.Left;
                    if (centerAligned)
                        x = _area.Left + (_area.Width - size.Width) / 2;
                    y = Edge == Edge.Top ? _area.Top : bottom;
                }
            }
            else
            {
                if (target is { } box)
                {
                    x = Edge == Edge.Left ? box.Right + _margin : box.Left - _margin - size.Width;
                    y = box.Top;
                }
                else
                {
                    x = Edge == Edge.Left ? _area.Left : right;
                    y = _area.Top;
                }
            }

            return new Point(Math.Clamp(x, _area.Left, right), Math.Clamp(y, _area.Top, bottom));
        }
    }
}
