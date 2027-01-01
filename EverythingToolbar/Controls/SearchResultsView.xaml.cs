using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.DependencyInjection;
using EverythingToolbar.Behaviors;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Icons;
using EverythingToolbar.ViewModels;
using NLog;

namespace EverythingToolbar.Controls
{
    public sealed class SearchResultsList : ListView
    {
        internal bool SelectResults(IEnumerable<SearchResult> results) => SetSelectedItems(results);
    }

    public partial class SearchResultsView
    {
        public static readonly DependencyProperty SelectedSearchResultProperty = DependencyProperty.Register(
            nameof(SelectedSearchResult),
            typeof(SearchResult),
            typeof(SearchResultsView),
            new PropertyMetadata(null)
        );

        public SearchResult? SelectedSearchResult
        {
            get => (SearchResult?)GetValue(SelectedSearchResultProperty);
            set => SetValue(SelectedSearchResultProperty, value);
        }

        private static readonly ILogger Logger = ToolbarLogger.GetLogger<SearchResultsView>();
        private Point _dragStart;
        private int _lastScrolledIndex = -1;
        private ScrollViewer? _scrollViewer;
        private Action? _focusSelectedItem;
        private int? _touchId;
        private ListViewItem? _deferredSelectionItem;
        private bool _isDragging;
        private bool _isSlowQuerySpinnerVisible;
        private readonly DispatcherTimer _busyIndicatorTimer;
        private const int BusyIndicatorDelayMilliseconds = 2000;
        private int _selectionVersion;
        private int _anchor = -1;
        private int _extent = -1;
        private IReadOnlyList<SearchResult>? _additiveBase;
        private bool _applyingRange;
        private readonly SearchResultsViewModel _viewModel = Ioc.Default.GetRequiredService<SearchResultsViewModel>();
        private readonly DetailsView _detailsView;

        public SearchResultsView()
        {
            InitializeComponent();

            _detailsView = new DetailsView(
                SearchResultsListView,
                _viewModel.Settings,
                Ioc.Default.GetRequiredService<SearchState>()
            );

            SearchResultsListView.PreviewKeyDown += OnKeyPressed;
            SearchResultsListView.SelectionChanged += OnListSelectionChanged;
            SearchResultsListView.PreviewMouseLeftButtonDown += OnPreviewLeftMouseButtonDown;
            UpdateSelectionMode();

            SearchResultsListView.AddHandler(
                ScrollViewer.ScrollChangedEvent,
                new ScrollChangedEventHandler(OnScrollChanged)
            );
            SearchResultsListView.AddHandler(
                Thumb.DragStartedEvent,
                new DragStartedEventHandler(OnScrollBarDragStarted)
            );
            SearchResultsListView.AddHandler(
                Thumb.DragCompletedEvent,
                new DragCompletedEventHandler(OnScrollBarDragCompleted)
            );

            _busyIndicatorTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(BusyIndicatorDelayMilliseconds),
            };
            _busyIndicatorTimer.Tick += BusyIndicatorTimerElapsed;

            IsVisibleChanged += OnIsVisibleChanged;
            Unloaded += OnUnloaded;
        }

        private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!IsVisible)
                CancelRangeSelection();
            if (IsLoaded)
                _viewModel.Session.SetVisible(IsVisible);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _viewModel.Session.PropertyChanged -= OnSessionPropertyChanged;
            _viewModel.Session.PropertyChanged += OnSessionPropertyChanged;
            _viewModel.Session.ResultsReset -= OnResultsReset;
            _viewModel.Session.ResultsReset += OnResultsReset;
            _viewModel.Settings.PropertyChanged -= OnSettingsPropertyChanged;
            _viewModel.Settings.PropertyChanged += OnSettingsPropertyChanged;

            UpdateSelectionMode();
            _viewModel.Session.SetVisible(IsVisible);
            UpdateOverlays();

            // Let keyboard navigation move focus onto the selected item (see SearchCommands.SyncFocusToSelection).
            _focusSelectedItem ??= FocusSelectedItem;
            _viewModel.RegisterResultsList(_focusSelectedItem);

            _viewModel.Session.AutoSelect();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            CancelRangeSelection();
            _viewModel.Session.SetVisible(false);
            if (_focusSelectedItem != null)
                _viewModel.UnregisterResultsList(_focusSelectedItem);

            _busyIndicatorTimer.Stop();

            _viewModel.Session.PropertyChanged -= OnSessionPropertyChanged;
            _viewModel.Session.ResultsReset -= OnResultsReset;
            _viewModel.Settings.PropertyChanged -= OnSettingsPropertyChanged;
        }

        private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ISettings.IsDoubleClickToOpen))
                UpdateSelectionMode();
        }

        private void UpdateSelectionMode()
        {
            SelectionMode targetMode = _viewModel.IsDoubleClickToOpen ? SelectionMode.Extended : SelectionMode.Single;
            if (SearchResultsListView.SelectionMode == targetMode)
                return;

            CancelRangeSelection();
            if (targetMode == SelectionMode.Single && SearchResultsListView.SelectedItems.Count > 1)
            {
                int primary = SearchResultsListView.SelectedIndex;
                SearchResultsListView.SelectedItems.Clear();
                SearchResultsListView.SelectedIndex = primary;
            }

            SearchResultsListView.SelectionMode = targetMode;
        }

        private void CancelRangeSelection(bool resetAdditiveBase = true)
        {
            _selectionVersion++;
            if (resetAdditiveBase)
                _additiveBase = null;
        }

        private async void SelectRange(int anchor, int target, bool additive, bool scroll = true)
        {
            try
            {
                CancelRangeSelection(resetAdditiveBase: !additive);
                int version = _selectionVersion;
                int count = Math.Abs(target - anchor) + 1;
                if (count > SearchSession.MaxSelectionRange)
                {
                    string message = string.Format(
                        Properties.Resources.SelectionRangeLimit,
                        SearchSession.MaxSelectionRange
                    );
                    _ = FluentMessageBox.CreateRegular(message, string.Empty).ShowDialogAsync();
                    return;
                }

                if (additive)
                    _additiveBase ??= _viewModel.Session.SelectedResults;

                IReadOnlyList<SearchResult> range = await _viewModel.Session.GetSelectionRangeAsync(
                    Math.Min(anchor, target),
                    count
                );
                if (
                    version != _selectionVersion
                    || range.Count != count
                    || range.Any(r => string.IsNullOrEmpty(r.FullPathAndFileName))
                )
                    return;

                _applyingRange = true;
                try
                {
                    IReadOnlyList<SearchResult> selection =
                        additive && _additiveBase != null ? _additiveBase.Union(range).ToList() : range;
                    if (!_viewModel.Session.WithCachedResults(() => SearchResultsListView.SelectResults(selection)))
                    {
                        Logger.Warn("Could not resolve all items in the selection.");
                        return;
                    }
                }
                finally
                {
                    _applyingRange = false;
                }

                _anchor = anchor;
                _extent = target;
                if (scroll)
                {
                    _lastScrolledIndex = target;
                    ScrollIndexIntoView(target);
                    FocusItemAtIndex(target);
                }
            }
            catch (Exception e)
            {
                Logger.Warn(e, "Failed to apply range selection.");
            }
        }

        private void FocusSelectedItem() => FocusItemAtIndex(SearchResultsListView.SelectedIndex);

        private void FocusItemAtIndex(int index)
        {
            // Defer past the pending scroll/layout so the container exists even after a jump (virtualization).
            Dispatcher.BeginInvoke(
                new Action(() =>
                {
                    if (
                        index >= 0
                        && SearchResultsListView.ItemContainerGenerator.ContainerFromIndex(index)
                            is ListViewItem container
                    )
                        Keyboard.Focus(container);
                }),
                DispatcherPriority.Input
            );
        }

        private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SearchSession.IsBusy))
                OnCollectionIsBusyChanged();
            else if (e.PropertyName == nameof(SearchSession.Status))
                UpdateOverlays();
        }

        private void OnListSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_applyingRange)
            {
                CancelRangeSelection();
                int addedIndex = e.AddedItems.Count == 1 ? SearchResultsListView.Items.IndexOf(e.AddedItems[0]) : -1;
                _anchor = _extent = addedIndex >= 0 ? addedIndex : SearchResultsListView.SelectedIndex;
            }
            List<SearchResult> selectedResults = SearchResultsListView
                .SelectedItems.OfType<SearchResult>()
                .Where(r => !string.IsNullOrEmpty(r.FullPathAndFileName))
                .ToList();
            _viewModel.Session.SetSelectedResults(selectedResults);

            var selectedIndex = SearchResultsListView.SelectedIndex;
            if (selectedIndex < 0)
            {
                _lastScrolledIndex = -1;
                return;
            }

            if (_applyingRange || selectedIndex == _lastScrolledIndex)
                return;

            _lastScrolledIndex = selectedIndex;

            ScrollIndexIntoView(selectedIndex);
        }

        private void ScrollIndexIntoView(int index)
        {
            var scrollViewer = GetListScrollViewer();
            if (scrollViewer == null)
            {
                // Template not realized yet; try item-based scrolling instead
                if (SearchResultsListView.SelectedItem != null)
                    SearchResultsListView.ScrollIntoView(SearchResultsListView.SelectedItem);
                return;
            }

            if (index == 0)
            {
                scrollViewer.ScrollToTop();
                return;
            }

            var viewportItems = scrollViewer.ViewportHeight;
            if (viewportItems <= 0)
                return;

            var topItem = scrollViewer.VerticalOffset;

            if (index < topItem)
                scrollViewer.ScrollToVerticalOffset(index);
            else if (index >= topItem + viewportItems)
                scrollViewer.ScrollToVerticalOffset(Math.Max(0, index - viewportItems + 1));
        }

        private ScrollViewer? GetListScrollViewer()
        {
            if (_scrollViewer != null && SearchResultsListView.IsAncestorOf(_scrollViewer))
                return _scrollViewer;

            _scrollViewer = FindVisualChild<ScrollViewer>(SearchResultsListView);
            return _scrollViewer;
        }

        internal static T? FindVisualChild<T>(DependencyObject parent)
            where T : DependencyObject
        {
            var childCount = VisualTreeHelper.GetChildrenCount(parent);
            for (var i = 0; i < childCount; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T typed)
                    return typed;

                var descendant = FindVisualChild<T>(child);
                if (descendant != null)
                    return descendant;
            }

            return null;
        }

        private void OnResultsReset(bool preservePosition)
        {
            CancelRangeSelection();
            _anchor = _extent = -1;
            if (preservePosition)
            {
                int savedIndex = _viewModel.Session.SelectedIndex;
                Dispatcher.BeginInvoke(() =>
                {
                    int totalCount = _viewModel.Session.TotalCount;
                    int restoredIndex = savedIndex >= 0 && totalCount > 0 ? Math.Min(savedIndex, totalCount - 1) : -1;
                    _lastScrolledIndex = restoredIndex;
                    _viewModel.Session.SelectedIndex = restoredIndex;
                });
                return;
            }

            _lastScrolledIndex = -1;
            GetListScrollViewer()?.ScrollToTop();
            Dispatcher.BeginInvoke(_viewModel.Session.AutoSelect);
        }

        private void OnCollectionIsBusyChanged()
        {
            if (_viewModel.Session.IsBusy)
            {
                if (!_busyIndicatorTimer.IsEnabled)
                {
                    _busyIndicatorTimer.Start();
                }
            }
            else
            {
                _busyIndicatorTimer.Stop();
                _isSlowQuerySpinnerVisible = false;
                UpdateOverlays();
            }
        }

        private void BusyIndicatorTimerElapsed(object? sender, EventArgs e)
        {
            _busyIndicatorTimer.Stop();

            if (!_viewModel.Session.IsBusy)
                return;

            _isSlowQuerySpinnerVisible = true;
            UpdateOverlays();
        }

        private void UpdateOverlays()
        {
            EverythingStatus status = _viewModel.Session.Status;
            if (status != EverythingStatus.Ready)
            {
                _busyIndicatorTimer.Stop();
                _isSlowQuerySpinnerVisible = false;
            }

            UnavailableOverlay.Visibility =
                status == EverythingStatus.Unavailable ? Visibility.Visible : Visibility.Collapsed;

            bool showSpinner =
                status is EverythingStatus.Starting or EverythingStatus.LoadingDatabase || _isSlowQuerySpinnerVisible;
            SpinnerOverlay.Visibility = showSpinner ? Visibility.Visible : Visibility.Collapsed;
            SpinnerStatusText.Visibility =
                status == EverythingStatus.LoadingDatabase ? Visibility.Visible : Visibility.Hidden;
            SearchResultsListView.Opacity = showSpinner ? 0.3 : 1.0;
        }

        private void OnStartEverythingClicked(object sender, RoutedEventArgs e)
        {
            _viewModel.StartEverything();
        }

        private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            _viewModel.Session.VisiblePageCount = Math.Max(1, (int)e.ViewportHeight);
        }

        private void OnScrollBarDragStarted(object sender, DragStartedEventArgs e)
        {
            _viewModel.Session.IsAsync = false;
        }

        private void OnScrollBarDragCompleted(object sender, DragCompletedEventArgs e)
        {
            _viewModel.Session.IsAsync = true;
        }

        private void OnPreviewLeftMouseButtonDown(object sender, MouseButtonEventArgs e)
        {
            _deferredSelectionItem = null;

            if (e.OriginalSource is not DependencyObject source)
                return;

            ListViewItem? item = ItemsControl.ContainerFromElement(SearchResultsListView, source) as ListViewItem;
            if (item == null)
                return;

            if (!_viewModel.IsDoubleClickToOpen)
            {
                // Prevents deselecting an item when Ctrl is held down and clicking on an already selected item
                if (Keyboard.Modifiers == ModifierKeys.Control && item.IsSelected)
                    e.Handled = true;
                return;
            }

            int index = SearchResultsListView.ItemContainerGenerator.IndexFromContainer(item);
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && index >= 0)
            {
                e.Handled = true;
                item.Focus();
                SelectRange(Math.Max(0, _anchor), index, Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
                return;
            }
            CancelRangeSelection();

            // Preserve multi-selection on mouse down so dragging multiple selected items does not collapse
            // the selection before MouseMove starts DragDrop. If no drag occurs, MouseUp collapses it.
            if (
                Keyboard.Modifiers == ModifierKeys.None
                && e.ClickCount == 1
                && item.IsSelected
                && SearchResultsListView.SelectedItems.Count > 1
            )
            {
                _deferredSelectionItem = item;
                _dragStart = PointToScreen(Mouse.GetPosition(this));
                item.Focus();
                e.Handled = true;
            }
        }

        private void OnKeyPressed(object? sender, KeyEventArgs e)
        {
            if (
                _viewModel.IsDoubleClickToOpen
                && Keyboard.Modifiers is ModifierKeys.Shift or (ModifierKeys.Shift | ModifierKeys.Control)
            )
            {
                int last = _viewModel.Session.TotalCount - 1;
                int current = _extent;
                int page = _viewModel.Session.VisiblePageCount;
                int? target = e.Key switch
                {
                    Key.Up => current - 1,
                    Key.Down => current + 1,
                    Key.PageUp => current - page,
                    Key.PageDown => current + page,
                    Key.Home => 0,
                    Key.End => last,
                    _ => null,
                };
                if (target.HasValue && last >= 0)
                {
                    e.Handled = true;
                    SelectRange(
                        Math.Max(0, _anchor),
                        Math.Clamp(target.Value, 0, last),
                        Keyboard.Modifiers.HasFlag(ModifierKeys.Control)
                    );
                    return;
                }
            }
            if (
                Keyboard.Modifiers == ModifierKeys.None
                && _viewModel.Session.SelectedCount > 1
                && _extent >= 0
                && e.Key is Key.Up or Key.Down or Key.PageUp or Key.PageDown
            )
            {
                _viewModel.Session.SelectedIndex = _extent;
            }
            if (e.Key == Key.Space)
            {
                _viewModel.PreviewSelected();
                e.Handled = true;
                return;
            }
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.A)
            {
                if (_viewModel.IsDoubleClickToOpen && _viewModel.Session.TotalCount > 0)
                    SelectRange(0, _viewModel.Session.TotalCount - 1, additive: false, scroll: false);
                e.Handled = true;
                return;
            }
            if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.C)
            {
                _viewModel.CopySelectedPath();
                e.Handled = true;
                return;
            }
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C)
            {
                _viewModel.CopySelected();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape)
            {
                _viewModel.HideWindow();
                e.Handled = true;
                return;
            }

            if (_viewModel.TryHandleResultsGesture(e.Key, e.SystemKey, Keyboard.Modifiers))
                e.Handled = true;
        }

        private void OpenFilePath(object sender, RoutedEventArgs e)
        {
            _viewModel.OpenSelectedPath();
        }

        private void CopyPathToClipBoard(object sender, RoutedEventArgs e)
        {
            _viewModel.CopySelectedPath();
        }

        private void CopyFileNameToClipboard(object sender, RoutedEventArgs e)
        {
            _viewModel.CopySelectedFileName();
        }

        private void OpenWith(object sender, RoutedEventArgs e)
        {
            _viewModel.OpenSelectedWith();
        }

        private void ShowInEverything(object sender, RoutedEventArgs e)
        {
            _viewModel.ShowSelectedInEverything();
        }

        private void CopyFile(object sender, RoutedEventArgs e)
        {
            _viewModel.CopySelected();
        }

        private void SingleClickSearchResult(object sender, MouseEventArgs e)
        {
            if (_deferredSelectionItem != null)
            {
                ListViewItem deferred = _deferredSelectionItem;
                _deferredSelectionItem = null;

                if (!_isDragging)
                {
                    int index = SearchResultsListView.ItemContainerGenerator.IndexFromContainer(deferred);
                    SearchResultsListView.SelectedItems.Clear();
                    SearchResultsListView.SelectedIndex = index;
                }
            }

            if (!_viewModel.IsDoubleClickToOpen)
                OpenWithMouseClick();
        }

        private void DoubleClickSearchResult(object sender, MouseEventArgs e)
        {
            _deferredSelectionItem = null;
            if (
                _viewModel.IsDoubleClickToOpen
                && (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            )
                return;
            if (_viewModel.IsDoubleClickToOpen)
                OpenWithMouseClick();
        }

        private void Open(object sender, RoutedEventArgs e)
        {
            _viewModel.OpenSelected();
        }

        private void OpenWithMouseClick()
        {
            switch (Keyboard.Modifiers)
            {
                case ModifierKeys.Alt:
                    _viewModel.ShowSelectedProperties();
                    break;
                case ModifierKeys.Control:
                    _viewModel.OpenSelectedPath();
                    break;
                case ModifierKeys.Shift:
                    _viewModel.ShowSelectedInEverything();
                    break;
                default:
                    _viewModel.OpenSelected();
                    break;
            }
            SearchResultsListView.SelectedIndex = -1;
        }

        private void RunAsAdmin(object sender, RoutedEventArgs e)
        {
            _viewModel.RunSelectedAsAdmin();
        }

        private void ShowFileProperties(object sender, RoutedEventArgs e)
        {
            _viewModel.ShowSelectedProperties();
        }

        private void ShowFileWindowsContextMenu(object sender, RoutedEventArgs e)
        {
            _viewModel.ShowSelectedWindowsContextMenu();
        }

        private void OnOpenWithSubmenuOpened(object sender, RoutedEventArgs e)
        {
            IReadOnlyList<SearchResult> selectedResults = _viewModel.Session.SelectedResults;
            if (sender is not MenuItem menuItem || selectedResults.Count == 0)
                return;

            // Remove previously injected custom-action items (everything before the static separator),
            // rather than assuming a fixed count of trailing static entries.
            while (menuItem.Items.Count > 0 && menuItem.Items[0] is not Separator)
                menuItem.Items.RemoveAt(0);

            List<Rule> actions = _viewModel.GetMatchingCustomActions(selectedResults);

            if (actions.Count == 0)
            {
                menuItem.Items.Insert(
                    0,
                    new MenuItem { Header = Properties.Resources.ContextMenuOpenWithNoCustomActions, IsEnabled = false }
                );
            }
            else
            {
                for (int i = 0; i < actions.Count; i++)
                {
                    Rule action = actions[i];
                    MenuItem actionMenuItem = new()
                    {
                        Header = action.Name,
                        Tag = action.Command,
                        DataContext = action,
                    };
                    var actionIcon = CustomActionIcons.Load(action.Command);
                    if (actionIcon != null)
                    {
                        actionMenuItem.Icon = new Image
                        {
                            Width = 16,
                            Height = 16,
                            Source = actionIcon,
                        };
                    }
                    actionMenuItem.Click += OpenWithCustomAction;
                    menuItem.Items.Insert(i, actionMenuItem);
                }
            }

            MenuAccessKeys.Apply(menuItem);
        }

        private void OpenWithCustomAction(object sender, RoutedEventArgs e)
        {
            IReadOnlyList<SearchResult> selectedResults = _viewModel.Session.SelectedResults;
            if (selectedResults.Count == 0)
                return;

            var menuItem = sender as MenuItem;
            var command = menuItem?.Tag?.ToString() ?? "";
            foreach (SearchResult result in selectedResults)
                _viewModel.TryRunCustomAction(result, command);
        }

        private void OnListViewItemMouseDown(object sender, MouseButtonEventArgs e)
        {
            _dragStart = PointToScreen(Mouse.GetPosition(this));
        }

        private void OnListViewItemMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
                return;

            TryStartDragDrop(PointToScreen(Mouse.GetPosition(this)));
        }

        private void OnListViewItemTouchDown(object sender, TouchEventArgs e)
        {
            _touchId = e.TouchDevice.Id;
            _dragStart = PointToScreen(e.GetTouchPoint(this).Position);
        }

        private void OnListViewItemTouchMove(object sender, TouchEventArgs e)
        {
            if (_touchId != e.TouchDevice.Id)
                return;

            if (TryStartDragDrop(PointToScreen(e.GetTouchPoint(this).Position)))
                _touchId = null;
        }

        private void OnListViewItemTouchUp(object sender, TouchEventArgs e)
        {
            if (_touchId == e.TouchDevice.Id)
                _touchId = null;
        }

        private bool TryStartDragDrop(Point currentPosition)
        {
            IReadOnlyList<SearchResult> selectedResults = _viewModel.Session.SelectedResults;
            if (selectedResults.Count == 0)
                return false;

            var diff = _dragStart - currentPosition;

            if (
                Math.Abs(diff.X) <= SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(diff.Y) <= SystemParameters.MinimumVerticalDragDistance
            )
                return false;

            string[] files = selectedResults.Select(r => r.FullPathAndFileName).ToArray();
            var data = new DataObject(DataFormats.FileDrop, files);
            data.SetData(DataFormats.Text, string.Join(Environment.NewLine, files));

            _deferredSelectionItem = null;
            _isDragging = true;
            try
            {
                DragDrop.DoDragDrop(SearchResultsListView, data, DragDropEffects.All);
            }
            finally
            {
                _isDragging = false;
            }
            return true;
        }

        private void OnContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (_viewModel.Session.SelectedCount == 0 || _detailsView.IsInHeader(e.OriginalSource))
                return;

            if (_viewModel.IsSystemContextMenuDefault != (Keyboard.Modifiers == ModifierKeys.Shift))
            {
                _viewModel.ShowSelectedWindowsContextMenu();
                e.Handled = true;
                return;
            }

            if (Resources["ListViewItemContextMenu"] is ContextMenu contextMenu)
            {
                UpdateContextMenuItems(contextMenu);
            }
        }

        private void UpdateContextMenuItems(ContextMenu contextMenu)
        {
            IReadOnlyList<SearchResult> selectedResults = _viewModel.Session.SelectedResults;
            if (selectedResults.Count == 0)
                return;

            bool isMultiSelect = selectedResults.Count > 1;

            MenuItem? runAsAdminItem = contextMenu
                .Items.OfType<MenuItem>()
                .FirstOrDefault(mi => mi.Name == "OpenAsAdminMenuItem");
            if (runAsAdminItem != null)
            {
                string[] extensions = [".exe", ".bat", ".cmd"];
                bool allExecutable = selectedResults.All(result =>
                    result.IsFile
                    && extensions.Any(ext =>
                        result.FullPathAndFileName.EndsWith(ext, StringComparison.OrdinalIgnoreCase)
                    )
                );

                runAsAdminItem.Visibility = allExecutable ? Visibility.Visible : Visibility.Collapsed;
            }

            MenuItem? showInEverythingItem = contextMenu
                .Items.OfType<MenuItem>()
                .FirstOrDefault(mi => mi.Name == "ShowInEverythingMenuItem");
            if (showInEverythingItem != null)
                showInEverythingItem.IsEnabled = !isMultiSelect;

            foreach (MenuItem item in contextMenu.Items.OfType<MenuItem>())
            {
                MenuItem? chooseAppItem = item
                    .Items.OfType<MenuItem>()
                    .FirstOrDefault(mi => mi.Name == "OpenWithChooseAppMenuItem");
                if (chooseAppItem != null)
                {
                    chooseAppItem.IsEnabled = !isMultiSelect;
                    break;
                }
            }
        }
    }
}
