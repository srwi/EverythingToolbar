using System.Windows;
using CommunityToolkit.Mvvm.DependencyInjection;
using EverythingToolbar.ViewModels;

namespace EverythingToolbar.Controls
{
    public partial class SearchButton
    {
        public static readonly DependencyProperty UsePathIconProperty = DependencyProperty.Register(
            nameof(UsePathIcon),
            typeof(bool),
            typeof(SearchButton),
            new PropertyMetadata(false)
        );

        public bool UsePathIcon
        {
            get => (bool)GetValue(UsePathIconProperty);
            set => SetValue(UsePathIconProperty, value);
        }

        private readonly SearchButtonViewModel _viewModel = Ioc.Default.GetRequiredService<SearchButtonViewModel>();

        public SearchButton()
        {
            InitializeComponent();
            DataContext = _viewModel;
            Unloaded += (_, _) => _viewModel.Cleanup();
        }

        internal void SetActive(bool active) => _viewModel.IsActive = active;
    }
}
