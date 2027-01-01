using System;
using NLog;

namespace EverythingToolbar.Platform.Search
{
    public sealed class EverythingClientRouter(EverythingPipeClient pipeClient, EverythingIpcClient ipcClient)
        : IEverythingClientRouter
    {
        private static readonly ILogger Logger = LogManager.GetCurrentClassLogger();

        private bool _pipeClientUnavailable;
        private string? _instanceName;
        private bool _forceLegacySdk;
        private EverythingConnectionState? _ready;

        // EverythingConnection serializes probes on a worker. Only a ready client is handed to the UI.
        public EverythingConnectionState Probe(string instanceName, bool forceLegacySdk)
        {
            if (_instanceName != instanceName || _forceLegacySdk != forceLegacySdk)
            {
                pipeClient.SetInstanceName(instanceName);
                ipcClient.SetInstanceName(instanceName);
                _instanceName = instanceName;
                _forceLegacySdk = forceLegacySdk;
                _ready = null;
            }

            // Stay on SDK2 for confirmed Everything 1.4 installations until it disconnects.
            bool preferIpc =
                forceLegacySdk || _ready is { SupportsResultOmissions: false, IsEverything15Supported: false };
            IEverythingClient client = preferIpc ? ipcClient : pipeClient;
            EverythingStatus status = GetStatus(client);
            if (status == EverythingStatus.Unavailable && !forceLegacySdk)
            {
                client = preferIpc ? pipeClient : ipcClient;
                status = GetStatus(client);
            }

            if (status != EverythingStatus.Ready)
            {
                _ready = null;
                return new(status, InstanceName: instanceName);
            }

            bool areAttributesIndexed =
                client == pipeClient ? pipeClient.GetAreAttributesIndexed() : ipcClient.GetAreAttributesIndexed();
            if (_ready?.Client == client)
                return _ready = _ready with { AreAttributesIndexed = areAttributesIndexed };

            _ready = null;
            Version version = client.GetEverythingVersion();
            if (version.Major == 0)
                return new(EverythingStatus.Unavailable, InstanceName: instanceName);

            Logger.Info("Using {Client} for Everything {Version}.", client.GetType().Name, version);
            _ready = new(status, client, version, client == pipeClient, instanceName, areAttributesIndexed);
            return _ready;
        }

        private EverythingStatus GetStatus(IEverythingClient client)
        {
            if (client == ipcClient)
                return ipcClient.GetStatus();

            if (_pipeClientUnavailable)
                return EverythingStatus.Unavailable;

            try
            {
                return pipeClient.GetStatus();
            }
            catch (Exception e)
                when (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
            {
                _pipeClientUnavailable = true;
                Logger.Error(e, "The Everything 1.5 SDK3 client could not be loaded.");
                return EverythingStatus.Unavailable;
            }
        }
    }
}
