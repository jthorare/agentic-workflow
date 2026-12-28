using Aw.Kernel;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Host.RemoteLink;

/// <summary>The entry of the host this connect keeps. The link and the reports both change it, so every change goes through here, one at a time, and is written at once.</summary>
internal sealed class HostRecord(IRemoteHostStore store, SshHost host, RemoteHostEntry entry)
{
    private readonly Lock _lock = new();
    private RemoteHostEntry _entry = entry;

    internal SshHost Host { get; } = host;

    internal IRemoteHostStore Store { get; } = store;

    internal RemoteHostEntry Entry
    {
        get
        {
            lock (_lock)
            {
                return _entry;
            }
        }
    }

    internal Result<Unit> Change(Func<RemoteHostEntry, RemoteHostEntry> change)
    {
        lock (_lock)
        {
            _entry = change(_entry);
            return Store.Save(_entry);
        }
    }
}
