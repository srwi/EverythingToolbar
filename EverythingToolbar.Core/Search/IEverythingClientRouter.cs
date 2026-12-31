namespace EverythingToolbar.Core.Search
{
    public interface IEverythingClientRouter
    {
        EverythingConnectionState Probe(string instanceName, bool forceLegacySdk);
    }
}
