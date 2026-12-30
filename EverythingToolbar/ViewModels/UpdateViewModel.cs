using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EverythingToolbar.Properties;
using NLog;
using Wpf.Ui.Controls;

namespace EverythingToolbar.ViewModels
{
    // One instance per host so both surfaces follow the same check, download and cancellation.
    internal sealed partial class UpdateViewModel : ObservableObject
    {
        private enum State
        {
            Idle,
            Checking,
            Current,
            CheckFailed,
            Available,
            Downloading,
            Installing,
            Failed,
        }

        private static readonly ILogger Logger = ToolbarLogger.GetLogger<UpdateViewModel>();
        private readonly UpdateService _service;
        private readonly ISettings _settings;
        private State _state;
        private UpdateOffer? _offer;
        private int _progress;
        private bool _dismissed;

        public UpdateViewModel(UpdateService service, ISettings settings)
        {
            _service = service;
            _settings = settings;
            _settings.PropertyChanged += OnSettingsChanged;
        }

        public bool IsBusy => _state is State.Checking or State.Downloading or State.Installing;
        public bool CanDismissStatus => _state is State.Current or State.CheckFailed;
        public bool HasStatus
        {
            get => _state is not (State.Idle or State.Checking);
            set
            {
                if (!value && CanDismissStatus)
                    SetState(State.Idle);
            }
        }

        public bool ShowSecondaryInSettings => _state is State.Downloading or State.Failed;
        public InfoBarSeverity Severity =>
            _state is State.CheckFailed or State.Failed ? InfoBarSeverity.Error : InfoBarSeverity.Informational;

        public bool IsBannerVisible =>
            _offer != null
            && _settings.IsUpdateNotificationsEnabled
            && !_dismissed
            && (!Version.TryParse(_settings.SkippedUpdate, out Version? skipped) || skipped != _offer.Version);

        public string StatusText =>
            _state switch
            {
                State.Current => Resources.SettingsLatestVersionMessage,
                State.CheckFailed => Resources.UpdateCheckFailed,
                State.Available when _offer!.CanInstall && _service.IsDeskband =>
                    $"{Resources.UpdateBannerText} {_offer.Version}\n{Resources.UpdateRestartsExplorer}",
                State.Available => $"{Resources.UpdateBannerText} {_offer!.Version}",
                State.Downloading => Resources.UpdateDownloading.Replace("{progress}", $"{_progress}"),
                State.Installing => Resources.UpdateInstalling,
                State.Failed => Resources.UpdateFailed,
                _ => "",
            };

        public string PrimaryText =>
            _state switch
            {
                State.Available => _offer!.CanInstall ? Resources.UpdateBannerInstall : Resources.UpdateBannerDownload,
                State.Failed or State.CheckFailed => Resources.UpdateBannerRetry,
                State.Downloading or State.Installing => "",
                _ => Resources.SettingsCheckNow,
            };

        public string SecondaryText =>
            _state switch
            {
                State.Available => Resources.UpdateBannerSkip,
                State.Downloading => Resources.UpdateBannerCancel,
                State.Failed => Resources.UpdateBannerDownload,
                _ => "",
            };

        public ICommand? DismissCommand => _state == State.Failed ? DismissErrorCommand : null;

        private void SetState(State state)
        {
            _state = state;
            // All button labels, visibility and status depend on the same transition.
            OnPropertyChanged(string.Empty);
        }

        private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ISettings.IsUpdateNotificationsEnabled))
            {
                OnPropertyChanged(nameof(IsBannerVisible));
                _ = CheckAutomaticallyAsync();
            }
            else if (e.PropertyName == nameof(ISettings.SkippedUpdate))
                OnPropertyChanged(nameof(IsBannerVisible));
        }

        public Task CheckAutomaticallyAsync()
        {
            return _settings.IsUpdateNotificationsEnabled && _state == State.Idle
                ? CheckAsync(automatic: true)
                : Task.CompletedTask;
        }

        private async Task CheckAsync(bool automatic)
        {
            SetState(State.Checking);
            try
            {
                _offer = await _service.CheckAsync();
                SetState(
                    _offer != null ? State.Available
                    : automatic ? State.Idle
                    : State.Current
                );
            }
            catch (Exception e)
            {
                Logger.Info(e, "Failed to check for updates.");
                SetState(automatic ? State.Idle : State.CheckFailed);
            }
        }

        [RelayCommand]
        private async Task PrimaryAsync(CancellationToken token)
        {
            if (IsBusy)
                return;

            if (_offer == null)
                await CheckAsync(automatic: false);
            else if (_offer.CanInstall)
                await InstallAsync(_offer, token);
            else
                OpenReleasePage();
        }

        [RelayCommand]
        private void Secondary()
        {
            switch (_state)
            {
                case State.Available:
                    _settings.SkippedUpdate = _offer!.Version.ToString();
                    break;
                case State.Downloading:
                    PrimaryCommand.Cancel();
                    break;
                case State.Failed:
                    OpenReleasePage();
                    break;
            }
        }

        [RelayCommand]
        private void DismissError()
        {
            _dismissed = true;
            OnPropertyChanged(nameof(IsBannerVisible));
        }

        private static void OpenReleasePage()
        {
            const string url = "https://github.com/srwi/EverythingToolbar/releases/latest";
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to open the release page.");
            }
        }

        private async Task InstallAsync(UpdateOffer offered, CancellationToken token)
        {
            _dismissed = false;
            _progress = 0;
            SetState(State.Downloading);
            try
            {
                Progress<int> progress = new(value =>
                {
                    _progress = value;
                    OnPropertyChanged(nameof(StatusText));
                });
                _offer = await _service.InstallAsync(offered, progress, () => SetState(State.Installing), token);
                SetState(_offer == null ? State.Idle : State.Available);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                SetState(State.Available);
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to update to version {version}.", offered.Version);
                SetState(State.Failed);
            }
        }
    }
}
