using System;

namespace EverythingToolbar.Core.Search
{
    public enum EverythingStatus
    {
        Unavailable,
        Starting,
        LoadingDatabase,
        Ready,
    }

    public sealed record EverythingConnectionState(
        EverythingStatus Status,
        IEverythingClient? Client = null,
        Version? Version = null,
        bool SupportsResultOmissions = false,
        string InstanceName = "",
        bool AreAttributesIndexed = false
    )
    {
        public bool IsEverything15Supported => Version?.Minor >= 5;
    }
}
