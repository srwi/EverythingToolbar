using System;
using System.ComponentModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using EverythingToolbar.Controls;
using EverythingToolbar.ViewModels;

namespace EverythingToolbar.Settings
{
    [ObservableObject]
    public partial class Advanced
    {
        [ObservableProperty]
        private bool _isAutostartEnabled;

        partial void OnIsAutostartEnabledChanged(bool value)
        {
            _autostart.IsEnabled = value;
        }

        public ISettings Settings { get; } = Ioc.Default.GetRequiredService<ISettings>();
        private readonly IAutostart _autostart = Ioc.Default.GetRequiredService<IAutostart>();
        private readonly EverythingClientRouter _everythingClient =
            Ioc.Default.GetRequiredService<EverythingClientRouter>();

        public bool IsLauncher => Application.Current != null;

        public bool IsWindows11 => Environment.OSVersion.Version.Build >= 22000;

        public Advanced()
        {
            InitializeComponent();
            _isAutostartEnabled = _autostart.IsEnabled;
            DataContext = this;
            Settings.PropertyChanged += OnSettingsChanged;
            UpdatePanel.DataContext = Ioc.Default.GetRequiredService<UpdateViewModel>();
            UpdatePanel.PreviewMouseLeftButtonDown += UpdateBanner.IgnoreRepeatedClicks;
        }

        private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ISettings.IsForceLegacySdk))
            {
                _everythingClient.SetForceLegacySdk(Settings.IsForceLegacySdk);
            }
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Settings.PropertyChanged -= OnSettingsChanged;
            _everythingClient.SetInstanceName(Settings.InstanceName);
        }
    }
}
