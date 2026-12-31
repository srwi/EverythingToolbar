using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using EverythingToolbar.App.Helpers;
using EverythingToolbar.Core.Search;
using NLog;

namespace EverythingToolbar.App.Search
{
    public sealed class EverythingConnection : ObservableObject, IDisposable
    {
        private static readonly ILogger Logger = ToolbarLogger.GetLogger<EverythingConnection>();
        private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);
        private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(15);

        private readonly IEverythingClientRouter _router;
        private readonly ISettings _settings;
        private readonly Stopwatch _startup = new();
        private EverythingConnectionState _current = new(EverythingStatus.Ready);
        private bool _awaitingStartup;
        private bool _checking;
        private bool _requested;
        private bool _disposed;

        public EverythingConnection(IEverythingClientRouter router, ISettings settings)
        {
            _router = router;
            _settings = settings;
            _settings.PropertyChanged += OnSettingsChanged;
        }

        public bool IsVisible { get; private set; }

        public EverythingConnectionState Current
        {
            get => _current;
            private set => SetProperty(ref _current, value);
        }

        public void SetVisible(bool visible)
        {
            if (IsVisible == visible)
                return;

            IsVisible = visible;
            if (visible)
                CheckStatus();
        }

        public void NotifyStarting()
        {
            _awaitingStartup = true;
            _startup.Restart();
            Current = new(EverythingStatus.Starting);
            CheckStatus();
        }

        private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is not (nameof(ISettings.InstanceName) or nameof(ISettings.IsForceLegacySdk)))
                return;

            _awaitingStartup = false;
            _startup.Reset();
            CheckStatus();
        }

        // All state changes run on the UI thread. A request during a native call supersedes its
        // reply, but waits for that call to finish before touching either SDK again.
        public void CheckStatus()
        {
            if (_disposed)
                return;

            _requested = true;
            if (!_checking)
                _ = CheckStatusAsync();
        }

        private async Task CheckStatusAsync()
        {
            _checking = true;
            try
            {
                while (!_disposed && _requested)
                {
                    _requested = false;
                    string instanceName = _settings.InstanceName;
                    bool forceLegacy = _settings.IsForceLegacySdk;
                    EverythingConnectionState state;
                    try
                    {
                        state = await Task.Run(() => _router.Probe(instanceName, forceLegacy));
                    }
                    catch (Exception e)
                    {
                        Logger.Error(e, "Failed to check the Everything connection.");
                        state = new(EverythingStatus.Unavailable, InstanceName: instanceName);
                    }

                    if (_disposed || _requested)
                        continue;

                    if (
                        state.Status == EverythingStatus.Unavailable
                        && _startup.IsRunning
                        && _startup.Elapsed < StartupTimeout
                    )
                        state = new(EverythingStatus.Starting, InstanceName: instanceName);
                    else
                        _startup.Reset();

                    if (state.Status is EverythingStatus.Ready or EverythingStatus.Unavailable)
                        _awaitingStartup = false;

                    Current = state;
                    bool shouldPoll =
                        state.Status is EverythingStatus.Starting or EverythingStatus.LoadingDatabase
                        && (IsVisible || _awaitingStartup);
                    if (shouldPoll)
                    {
                        await Task.Delay(PollInterval);
                        _requested |= IsVisible || _awaitingStartup;
                    }
                }
            }
            finally
            {
                _checking = false;
            }
        }

        public void Dispose()
        {
            _disposed = true;
            _settings.PropertyChanged -= OnSettingsChanged;
        }
    }
}
