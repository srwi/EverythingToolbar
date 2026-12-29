using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using EverythingToolbar.Converters;
using Wpf.Ui.Controls;

namespace EverythingToolbar.Settings
{
    [ObservableObject]
    public partial class Advanced
    {
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(UpdateActivityVisible))]
        private bool _isCheckingForUpdates;

        public bool UpdateActivityVisible =>
            IsCheckingForUpdates || Updates.State is UpdateState.Downloading or UpdateState.Installing;

        public bool CheckForUpdatesButtonVisible => Updates.State == UpdateState.None;

        public bool InstallUpdateButtonVisible =>
            Updates.CanInstall && Updates.State is UpdateState.Available or UpdateState.Failed;

        public bool CancelUpdateButtonVisible => Updates.State == UpdateState.Downloading;

        public bool DownloadUpdateButtonVisible =>
            Updates.State == UpdateState.Failed || (Updates.State == UpdateState.Available && !Updates.CanInstall);

        public bool UpdateStatusVisible => Updates.State != UpdateState.None;

        public InfoBarSeverity UpdateStatusSeverity =>
            Updates.State == UpdateState.Failed ? InfoBarSeverity.Error : InfoBarSeverity.Informational;

        [ObservableProperty]
        private bool _noUpdatesBannerOpen;

        partial void OnNoUpdatesBannerOpenChanged(bool value)
        {
            // Setting the margin should be done using a style and trigger, but it's currently
            // hard to do while WPF UI styles are loaded as dynamic resources.
            NoUpdatesInfoBar.Margin = value ? new Thickness(0, 15, 0, 0) : new Thickness(0);
        }

        [ObservableProperty]
        private bool _isAutostartEnabled;

        partial void OnIsAutostartEnabledChanged(bool value)
        {
            _autostart.IsEnabled = value;
        }

        public ISettings Settings { get; } = Ioc.Default.GetRequiredService<ISettings>();
        public UpdateService Updates { get; } = Ioc.Default.GetRequiredService<UpdateService>();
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
            Updates.PropertyChanged += OnUpdatesChanged;
        }

        private void OnUpdatesChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(UpdateService.DownloadProgress) or nameof(UpdateService.StatusText))
                return;

            if (Updates.State != UpdateState.None)
                NoUpdatesBannerOpen = false;

            OnPropertyChanged(nameof(UpdateActivityVisible));
            OnPropertyChanged(nameof(CheckForUpdatesButtonVisible));
            OnPropertyChanged(nameof(InstallUpdateButtonVisible));
            OnPropertyChanged(nameof(CancelUpdateButtonVisible));
            OnPropertyChanged(nameof(DownloadUpdateButtonVisible));
            OnPropertyChanged(nameof(UpdateStatusVisible));
            OnPropertyChanged(nameof(UpdateStatusSeverity));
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
            Updates.PropertyChanged -= OnUpdatesChanged;
            _everythingClient.SetInstanceName(Settings.InstanceName);
        }

        private void OnResetTextScale(object sender, RoutedEventArgs e)
        {
            Settings.TextScalePercent = TextScaleConverter.DefaultPercent;
        }

        private async void OnCheckForUpdatesClicked(object sender, RoutedEventArgs e)
        {
            if (IsCheckingForUpdates)
                return;

            try
            {
                IsCheckingForUpdates = true;
                NoUpdatesBannerOpen = false;
                await Updates.CheckForUpdateAsync();
                NoUpdatesBannerOpen = Updates.State == UpdateState.None;
            }
            catch
            {
                NoUpdatesBannerOpen = false;
            }
            finally
            {
                IsCheckingForUpdates = false;
            }
        }

        // The buttons change after a click, so the second click of a double click would hit another button
        private void OnUpdateButtonMouseDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = e.ClickCount > 1;
        }

        private async void OnInstallUpdateClicked(object sender, RoutedEventArgs e)
        {
            await Updates.DownloadAndInstallAsync();
        }

        private void OnCancelUpdateClicked(object sender, RoutedEventArgs e)
        {
            Updates.CancelDownload();
        }

        private void OnDownloadUpdateClicked(object sender, RoutedEventArgs e)
        {
            Updates.OpenReleasePage();
        }
    }
}
