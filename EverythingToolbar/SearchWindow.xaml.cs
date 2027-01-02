using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using EverythingToolbar.Controls;
using EverythingToolbar.Settings;
using EverythingToolbar.ViewModels;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace EverythingToolbar
{
    public enum SearchWindowPlacementMode
    {
        Default,
        CursorMonitor,
        PreferPrimaryMonitor,
    }

    public sealed record ShowOptions(bool Activate, SearchWindowPlacementMode Placement, IntPtr Taskbar);

    public sealed class ShowingEventArgs(SearchWindowPlacementMode placement) : EventArgs
    {
        public SearchWindowPlacementMode Placement { get; } = placement;
    }

    public partial class SearchWindow
    {
        public event EventHandler<EventArgs>? Hiding;
        public event EventHandler<EventArgs>? Hidden;
        public event EventHandler<ShowingEventArgs>? Showing;

        private const int WM_SIZING = 0x0214;
        private const int WM_EXITSIZEMOVE = 0x0232;
        private const double MinPreviewPaneWidth = 240;
        private const double MinResultsWidth = 240;

        private bool _isFirstShow = true;
        private bool _isHiding;
        private bool _isResizing;
        private HwndSource? _hwndSource;
        private readonly SearchWindowViewModel _viewModel;
        private readonly SearchWindowController _controller;
        private readonly SearchWindowAnimator _animator;
        private readonly ISettings _settings;

        public SearchWindow(SearchWindowViewModel viewModel, SearchWindowController controller, ISettings settings)
            : base(viewModel.ThemeService, viewModel.WindowsPolicy)
        {
            _viewModel = viewModel;
            _controller = controller;
            _settings = settings;
            InitializeComponent();
            PreviewPane.Width = Math.Max(MinPreviewPaneWidth, _settings.PreviewPaneWidth);

            _animator = new SearchWindowAnimator(
                this,
                ContentGrid,
                SetTopmostBelowTaskbar,
                OnHidden,
                () => _viewModel.AnimationsDisabled,
                () => _viewModel.IsWindows11OrGreater
            );
        }

        private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
        {
            if (_viewModel.TryHandleWindowGesture(e.Key, e.SystemKey, Keyboard.Modifiers))
            {
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                Keyboard.ClearFocus();
                _controller.Dismiss();
                e.Handled = true;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey == Key.Space)
            {
                e.Handled = true;
            }
        }

        private void OnLostKeyboardFocus(object? sender, KeyboardFocusChangedEventArgs e)
        {
            if (e.NewFocus == null) // New focus outside application
            {
                _controller.NotifyFocusLostToOutside();
            }
        }

        private void OnPreviewPaneResize(object sender, DragDeltaEventArgs e)
        {
            // The handle is on the side facing the results, so dragging toward them makes the pane wider.
            SetPreviewPaneWidth(PreviewPane.Width - e.HorizontalChange);
        }

        private void OnPreviewPaneResizeCompleted(object sender, DragCompletedEventArgs e)
        {
            _settings.PreviewPaneWidth = (int)Math.Round(PreviewPane.Width);
        }

        // Keep room for the results when the window gets smaller. The saved width is left alone, so the pane
        // grows back once there is space again.
        private void OnResultsGridSizeChanged(object sender, SizeChangedEventArgs e)
        {
            SetPreviewPaneWidth(_settings.PreviewPaneWidth);
        }

        private void SetPreviewPaneWidth(double width)
        {
            double max = ResultsGrid.ActualWidth - MinResultsWidth;
            PreviewPane.Width = Math.Max(MinPreviewPaneWidth, Math.Min(width, max));
        }

        private void OpenSearchInEverything(object? sender, RoutedEventArgs e)
        {
            _viewModel.OpenSearchInEverything();
        }

        internal IntPtr ShownTaskbar { get; private set; }

        internal void Show(ShowOptions options)
        {
            bool moved = ShownTaskbar != options.Taskbar;
            ShownTaskbar = options.Taskbar;
            if (Visibility == Visibility.Visible && !_isHiding)
            {
                if (moved)
                    Showing?.Invoke(this, new ShowingEventArgs(options.Placement));

                if (options.Activate)
                    ActivateAndBringToFront();

                return;
            }

            _isHiding = false;

            if (_isFirstShow)
                PreWarm();

            ShowActivated = options.Activate;
            base.Show();

            if (options.Activate)
            {
                Dispatcher.BeginInvoke(new Action(ActivateAndBringToFront), DispatcherPriority.Input);
            }

            Showing?.Invoke(this, new ShowingEventArgs(options.Placement));
        }

        internal void HideAnimated()
        {
            if (Visibility != Visibility.Visible || _isHiding)
                return;

            _isHiding = true;
            Hiding?.Invoke(this, EventArgs.Empty);
        }

        internal void FocusSearchBox()
        {
            SearchBox.Focus();
        }

        internal void ShowOpenWithMenu() => SearchResultsView.ShowOpenWithMenu(SearchBox);

        internal SettingsWindow? OwnedSettingsWindow => OwnedWindows.OfType<SettingsWindow>().FirstOrDefault();

        internal void OpenSettingsWindow()
        {
            if (OwnedSettingsWindow is { } existing)
            {
                if (existing.WindowState == WindowState.Minimized)
                    existing.WindowState = WindowState.Normal;

                existing.Activate();
                return;
            }

            // An owned window inherits its owner's topmost Z order.
            Topmost = false;
            new SettingsWindow { Owner = this }.Show();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);

            if (!Topmost)
            {
                // Closing settings can activate its owner before WPF removes it from OwnedWindows.
                Dispatcher.BeginInvoke(() =>
                {
                    if (IsActive && IsVisible && !_isHiding)
                        SetTopmostBelowTaskbar();
                });
            }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            _hwndSource = PresentationSource.FromVisual(this) as HwndSource;
            _hwndSource?.AddHook(WndProc);
        }

        // Keep the singleton search window alive instead of closing it on Alt+F4 (Application.Shutdown ignores e.Cancel).
        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            e.Cancel = true;

            if (IsVisible)
            {
                Keyboard.ClearFocus();
                _controller.Dismiss();
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _hwndSource?.RemoveHook(WndProc);
            _hwndSource = null;

            base.OnClosed(e);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_SIZING)
            {
                _isResizing = true;
            }
            else if (msg == WM_EXITSIZEMOVE)
            {
                if (_isResizing)
                {
                    _isResizing = false;
                    if (ActualWidth > 0 && ActualHeight > 0)
                    {
                        _viewModel.SavePopupSize((int)Math.Round(ActualWidth), (int)Math.Round(ActualHeight));
                    }
                }
            }

            return IntPtr.Zero;
        }

        private void OnHidden()
        {
            _isHiding = false;

            // Push outside of screens to hide Windows' closing animation
            _animator.ClearAnimations();
            Top = 100000;
            Left = 100000;

            base.Hide();

            _animator.UnhookRendering();

            Dispatcher.BeginInvoke(
                () =>
                {
                    if (Visibility != Visibility.Visible)
                        _viewModel.ResetSearch();
                },
                DispatcherPriority.ApplicationIdle
            );

            ShownTaskbar = IntPtr.Zero;
            Hidden?.Invoke(this, EventArgs.Empty);
        }

        internal void PreWarm()
        {
            if (!_isFirstShow || Visibility == Visibility.Visible)
                return;

            _isFirstShow = false;

            // Park off-screen so the warm-up show can never flash on screen.
            Top = 100000;
            Left = 100000;

            Width = Math.Max(_viewModel.PopupWidth, MinWidth);
            Height = Math.Max(_viewModel.PopupHeight, MinHeight);

            ShowActivated = false;
            base.Show(); // Intentionally without firing Showing
            UpdateLayout();
            base.Hide(); // Intentionally without firing Hiding
        }

        private void ActivateAndBringToFront()
        {
            var hwnd = new WindowInteropHelper(this).Handle;

            Activate();
            NativeMethods.ForciblySetForegroundWindow(hwnd);
        }

        public void AnimateShow(double left, double top, double width, double height, Edge taskbarEdge)
        {
            _animator.AnimateShow(left, top, width, height, taskbarEdge);
        }

        public void AnimateHide(Edge taskbarEdge)
        {
            _animator.AnimateHide(taskbarEdge);
        }

        private void SetTopmostBelowTaskbar()
        {
            if (OwnedSettingsWindow != null)
                return;

            const int hwndTopmost = -1;

            const SET_WINDOW_POS_FLAGS flags =
                SET_WINDOW_POS_FLAGS.SWP_NOMOVE
                | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
                | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
                | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW;

            var hwnd = new WindowInteropHelper(this).Handle;
            var taskbarHwnd = ShownTaskbar;
            if (taskbarHwnd == IntPtr.Zero)
                taskbarHwnd = NativeMethods.FindTaskbarHandle();

            PInvoke.SetWindowPos((HWND)hwnd, (HWND)(IntPtr)hwndTopmost, 0, 0, 0, 0, flags);

            // The taskbar should always be above the search window
            if (taskbarHwnd != IntPtr.Zero)
                PInvoke.SetWindowPos((HWND)taskbarHwnd, (HWND)(IntPtr)hwndTopmost, 0, 0, 0, 0, flags);
        }
    }
}
