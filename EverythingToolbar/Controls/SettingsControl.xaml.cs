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
            var state = _viewModel.SearchState;
            if (state.Provider.Descriptor.Sorting is not { } sorting || state.Sort is not { } current)
                return;

            while (SortByMenu.Items[0] is MenuItem)
                SortByMenu.Items.RemoveAt(0);

            int index = 0;
            foreach (var option in sorting.Options)
            {
                var item = new MenuItem
                {
                    Header =
                        Properties.Resources.ResourceManager.GetString(option.LabelKey, Properties.Resources.Culture)
                        ?? option.LabelKey,
                    IsCheckable = true,
                    IsChecked = option == current.Option,
                };
                item.Click += (_, _) => ApplySort(state, option);
                SortByMenu.Items.Insert(index++, item);
            }

            SortAscendingMenuItem.IsChecked = !current.Descending;
            SortDescendingMenuItem.IsChecked = current.Descending;
        }

        internal static void ApplySort(SearchState state, SortOption? option = null, bool? descending = null)
        {
            if (!state.TrySetSort(option, descending))
                FluentMessageBox
                    .CreateRegular(
                        Properties.Resources.MessageBoxFastSortUnavailable,
                        Properties.Resources.MessageBoxFastSortUnavailableTitle
                    )
                    .ShowDialogAsync();
        }

        private void OnSortAscendingClicked(object sender, RoutedEventArgs e) =>
            ApplySort(_viewModel.SearchState, descending: false);

        private void OnSortDescendingClicked(object sender, RoutedEventArgs e) =>
            ApplySort(_viewModel.SearchState, descending: true);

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
