using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.DependencyInjection;
using EverythingToolbar.ViewModels;

namespace EverythingToolbar.Controls
{
    public partial class SearchResultPreviewPane
    {
        private readonly SearchResultPreviewPaneViewModel _viewModel =
            Ioc.Default.GetRequiredService<SearchResultPreviewPaneViewModel>();

        public SearchResultPreviewPane()
        {
            InitializeComponent();
            DataContext = _viewModel;
            Loaded += (_, _) => _viewModel.Attach();
            Unloaded += (_, _) => _viewModel.Detach();
        }

        private void OnActionButtonClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel.HasSelection && sender is Button { DataContext: PreviewActionItem item })
                item.Action();
        }
    }
}
