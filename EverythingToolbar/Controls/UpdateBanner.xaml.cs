using System;
using System.ComponentModel;
using System.Windows;
using CommunityToolkit.Mvvm.DependencyInjection;
using NLog;

namespace EverythingToolbar.Controls
{
    public partial class UpdateBanner
    {
        private static readonly ILogger Logger = ToolbarLogger.GetLogger<UpdateBanner>();
        private readonly ISettings _settings = Ioc.Default.GetRequiredService<ISettings>();
        private readonly UpdateService _updateService = Ioc.Default.GetRequiredService<UpdateService>();

        public UpdateBanner()
        {
            InitializeComponent();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _updateService.PropertyChanged -= OnUpdateServiceChanged;
            _updateService.PropertyChanged += OnUpdateServiceChanged;
            _settings.PropertyChanged -= OnSettingsChanged;
            _settings.PropertyChanged += OnSettingsChanged;
            CheckForUpdate();
        }

        private async void CheckForUpdate()
        {
            Refresh();

            try
            {
                if (_settings.IsUpdateNotificationsEnabled)
                    await _updateService.CheckForUpdateAsync();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to check for updates.");
            }
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            _updateService.PropertyChanged -= OnUpdateServiceChanged;
            _settings.PropertyChanged -= OnSettingsChanged;
        }

        private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ISettings.IsUpdateNotificationsEnabled))
                CheckForUpdate();
        }

        private void OnUpdateServiceChanged(object? sender, PropertyChangedEventArgs e)
        {
            Refresh();
        }

        private void Refresh()
        {
            Banner.Text = _updateService.StatusText;
            (Banner.PrimaryButtonText, Banner.SecondaryButtonText) = _updateService.State switch
            {
                UpdateState.Available when _updateService.CanInstall => (
                    Properties.Resources.UpdateBannerInstall,
                    Properties.Resources.UpdateBannerSkip
                ),
                UpdateState.Available => (
                    Properties.Resources.UpdateBannerDownload,
                    Properties.Resources.UpdateBannerSkip
                ),
                UpdateState.Downloading => ("", Properties.Resources.UpdateBannerCancel),
                UpdateState.Failed => (
                    Properties.Resources.UpdateBannerRetry,
                    Properties.Resources.UpdateBannerDownload
                ),
                _ => ("", ""),
            };

            var isVisible = _updateService.State switch
            {
                UpdateState.None => false,
                UpdateState.Available => _settings.IsUpdateNotificationsEnabled
                    && _updateService.LatestVersion != TryGetSkippedUpdate(),
                _ => true,
            };
            Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
        }

        private Version? TryGetSkippedUpdate()
        {
            return Version.TryParse(_settings.SkippedUpdate, out var version) ? version : null;
        }

        private async void OnPrimaryButtonClicked(object sender, EventArgs e)
        {
            if (_updateService.CanInstall)
                await _updateService.DownloadAndInstallAsync();
            else
                _updateService.OpenReleasePage();
        }

        private void OnSecondaryButtonClicked(object sender, EventArgs e)
        {
            switch (_updateService.State)
            {
                case UpdateState.Available:
                    _settings.SkippedUpdate = _updateService.LatestVersion?.ToString() ?? "";
                    Refresh();
                    break;
                case UpdateState.Downloading:
                    _updateService.CancelDownload();
                    break;
                case UpdateState.Failed:
                    _updateService.OpenReleasePage();
                    break;
            }
        }
    }
}
