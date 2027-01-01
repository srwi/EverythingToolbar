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
    }
}
