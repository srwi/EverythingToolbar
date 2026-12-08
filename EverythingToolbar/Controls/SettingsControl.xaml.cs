using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using CommunityToolkit.Mvvm.DependencyInjection;
using EverythingToolbar.Settings;
using EverythingToolbar.ViewModels;

namespace EverythingToolbar.Controls
{
    public partial class SettingsControl
    {
        private readonly SettingsControlViewModel _viewModel =
            Ioc.Default.GetRequiredService<SettingsControlViewModel>();

        public SettingsControl()
        {
            InitializeComponent();
            DataContext = _viewModel;

            SelectSortType();
        }

        private void OpenSettingsWindow(object sender, RoutedEventArgs e)
        {
            if (Window.GetWindow(this) is not SearchWindow searchWindow)
                return;

            if (searchWindow.OwnedSettingsWindow is { } existing)
            {
                if (existing.WindowState == WindowState.Minimized)
                    existing.WindowState = WindowState.Normal;

                existing.Activate();
                return;
            }

            // An owned window inherits its owner's topmost Z order.
            searchWindow.Topmost = false;
            new SettingsWindow { Owner = searchWindow }.Show();
        }

        private void OnSortByMenuOpened(object sender, RoutedEventArgs e)
        {
            SelectSortType();
        }

        private void OnSortByClicked(object sender, RoutedEventArgs e)
        {
            if (sender is not MenuItem selectedItem)
                return;

            int selectedIndex = SortByMenu.Items.IndexOf(selectedItem);

            if (!_viewModel.TrySetSortBy(selectedIndex))
            {
                FluentMessageBox
                    .CreateRegular(
                        Properties.Resources.MessageBoxFastSortUnavailable,
                        Properties.Resources.MessageBoxFastSortUnavailableTitle
                    )
                    .ShowDialogAsync();
            }
            else
            {
                _viewModel.SearchState.UseSettingsSortKey();
            }

            SelectSortType();
        }

        private void OnSortAscendingClicked(object sender, RoutedEventArgs e)
        {
            _viewModel.SearchState.UseSettingsSortDirection();
            _viewModel.SetSortDescending(false);
            SelectSortType();
        }

        private void OnSortDescendingClicked(object sender, RoutedEventArgs e)
        {
            _viewModel.SearchState.UseSettingsSortDirection();
            _viewModel.SetSortDescending(true);
            SelectSortType();
        }

        private void SelectSortType()
        {
            var searchState = _viewModel.SearchState;

            foreach (var item in SortByMenu.Items)
            {
                if (item is MenuItem menuItem)
                    menuItem.IsChecked = false;
            }

            if (SortByMenu.Items[(int)searchState.EffectiveSortBy] is MenuItem sortByMenuItem)
                sortByMenuItem.IsChecked = true;

            if (searchState.EffectiveIsSortDescending)
                SortDescendingMenuItem.IsChecked = true;
            else
                SortAscendingMenuItem.IsChecked = true;
        }

        private void OpenButtonContextMenu(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button)
                return;

            if (button.ContextMenu is not { } contextMenu)
                return;

            contextMenu.PlacementTarget = button;
            contextMenu.Placement = PlacementMode.Bottom;
            contextMenu.IsOpen = true;
        }

        private void TogglePreviewPane(object sender, RoutedEventArgs e)
        {
            _viewModel.TogglePreviewPane();
        }
    }
}
