using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using CommunityToolkit.Mvvm.DependencyInjection;
using EverythingToolbar.ViewModels;

namespace EverythingToolbar.Controls
{
    public partial class ToolbarControl
    {
        public static readonly DependencyProperty IsFixedLayoutProperty = DependencyProperty.Register(
            nameof(IsFixedLayout),
            typeof(bool),
            typeof(ToolbarControl),
            new PropertyMetadata(false, OnLayoutModeChanged)
        );

        public bool IsFixedLayout
        {
            get => (bool)GetValue(IsFixedLayoutProperty);
            set => SetValue(IsFixedLayoutProperty, value);
        }

        public static readonly DependencyProperty CollapseOnAutoHideProperty = DependencyProperty.Register(
            nameof(CollapseOnAutoHide),
            typeof(bool),
            typeof(ToolbarControl),
            new PropertyMetadata(false, OnLayoutModeChanged)
        );

        public bool CollapseOnAutoHide
        {
            get => (bool)GetValue(CollapseOnAutoHideProperty);
            set => SetValue(CollapseOnAutoHideProperty, value);
        }

        public static readonly DependencyProperty IsIconOnlyProperty = DependencyProperty.Register(
            nameof(IsIconOnly),
            typeof(bool),
            typeof(ToolbarControl),
            new PropertyMetadata(false)
        );

        public bool IsIconOnly
        {
            get => (bool)GetValue(IsIconOnlyProperty);
            private set => SetValue(IsIconOnlyProperty, value);
        }

        public static readonly DependencyProperty UsePathIconProperty = DependencyProperty.Register(
            nameof(UsePathIcon),
            typeof(bool),
            typeof(ToolbarControl),
            new PropertyMetadata(false)
        );

        public bool UsePathIcon
        {
            get => (bool)GetValue(UsePathIconProperty);
            set => SetValue(UsePathIconProperty, value);
        }

        private readonly ToolbarControlViewModel _viewModel = Ioc.Default.GetRequiredService<ToolbarControlViewModel>();

        private readonly BindingBase _searchTermBinding;
        private bool _active = true;

        internal TaskbarWindow? TaskbarWindow { get; set; }
        internal bool IsSearchBoxFocused => SearchBox.IsKeyboardFocusWithin;

        internal void FocusSearchBox() => SearchBox.Focus();

        internal void CaptureFocus() => Keyboard.Focus(KeyboardFocusCapture);

        internal void SetSearchActive(bool active) => SearchButton.SetActive(active);

        internal void SetActiveToolbar(bool active)
        {
            if (_active == active)
                return;

            _active = active;
            if (active)
            {
                SearchBox.SetBinding(SearchBox.SearchTermProperty, _searchTermBinding);
                _viewModel.SetIconMode(IsIconOnly);
            }
            else
            {
                SetSearchActive(false);
                BindingOperations.ClearBinding(SearchBox, SearchBox.SearchTermProperty);
                // With search-as-you-type off there can also be unsubmitted text.
                SearchBox.ClearInput();
            }
        }

        public ToolbarControl()
        {
            InitializeComponent();
            _searchTermBinding = BindingOperations.GetBindingBase(SearchBox, SearchBox.SearchTermProperty);
            SearchBox.PreviewGotKeyboardFocus += (_, _) => TaskbarWindow?.RequestActivation();
            SearchButton.Click += (_, _) =>
            {
                TaskbarWindow?.RequestActivation();
                _viewModel.ToggleSearchWindow();
            };
            Loaded += (_, _) => UpdateLayoutMode();
        }

        private static void OnLayoutModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ToolbarControl control)
            {
                control.UpdateLayoutMode();
            }
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);

            if (sizeInfo.WidthChanged)
            {
                UpdateLayoutMode();
            }
        }

        private void UpdateLayoutMode()
        {
            var grid = (Grid)Content;
            if (IsFixedLayout)
                grid.Margin = new Thickness(4, 2, 4, 2);
            else
                grid.ClearValue(MarginProperty);

            IsIconOnly =
                !IsFixedLayout
                && ((CollapseOnAutoHide && NativeMethods.IsTaskbarAutoHiding()) || ActualWidth is > 0 and < 70);
            if (_active && IsLoaded)
                _viewModel.SetIconMode(IsIconOnly);
        }

        protected override void OnInitialized(EventArgs e)
        {
            base.OnInitialized(e);
            UpdateLayoutMode();
        }

        private void OnSearchBoxLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            _viewModel.NotifyToolbarFocusChanged(false);

            if (_active && e.NewFocus == null) // New focus outside application
            {
                Keyboard.Focus(KeyboardFocusCapture);
            }
        }

        private void OnSearchBoxGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            _viewModel.ShowSearchWindow();
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            // Prevent explorer crash when pressing Alt + F4
            if (e.Key == Key.System && e.SystemKey == Key.F4)
            {
                e.Handled = true;
            }
        }

        private void OnGotFocus(object sender, RoutedEventArgs e)
        {
            _viewModel.NotifyToolbarFocusChanged(true);
        }
    }
}
