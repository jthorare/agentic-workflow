using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Tests.ConnectRemoteHost;

/// <summary>A hosts folder where the credential can't be written: the disk is full, or the file is not ours.</summary>
internal sealed class ReadOnlyTokenStore(IRemoteHostStore inner) : IRemoteHostStore
{
    public Result<IReadOnlyList<RemoteHostEntry>> List() => inner.List();

    public Result<RemoteHostEntry?> Find(SshHost host) => inner.Find(host);

    public Result<IDisposable?> Hold(SshHost host) => inner.Hold(host);

    public Result<Unit> Save(RemoteHostEntry entry) => inner.Save(entry);

    public Result<DeviceToken?> Token(SshHost host) => inner.Token(host);

    public Result<Unit> SaveToken(SshHost host, DeviceToken? token) => SindriErrors.HostStoreUnavailable.With("no space left");

    public Result<Unit> Publish(SshHost host, ControlEndpoint? endpoint) => inner.Publish(host, endpoint);

    public Result<Unit> Forget(SshHost host) => inner.Forget(host);
}
