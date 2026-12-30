using System;
using System.Windows.Input;
using CommunityToolkit.Mvvm.DependencyInjection;
using EverythingToolbar.ViewModels;

namespace EverythingToolbar.Controls
{
    public partial class UpdateBanner
    {
        private readonly UpdateViewModel _updates = Ioc.Default.GetRequiredService<UpdateViewModel>();

        public UpdateBanner()
        {
            InitializeComponent();
            DataContext = _updates;
            Loaded += async (_, _) => await _updates.CheckAutomaticallyAsync();
            PreviewMouseLeftButtonDown += IgnoreRepeatedClicks;
        }

        // A second click could hit a different action when the update state changes.
        internal static void IgnoreRepeatedClicks(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount > 1)
                e.Handled = true;
        }

        private void OnPrimaryButtonClicked(object sender, EventArgs e) => _updates.PrimaryCommand.Execute(null);

        private void OnSecondaryButtonClicked(object sender, EventArgs e) => _updates.SecondaryCommand.Execute(null);
    }
}
