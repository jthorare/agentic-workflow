using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Infrastructure.Tunnel;
using Aw.Sindri.Testing.Tunnel;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Tunnel;

[Lane(TestLane.Integration)]
public sealed class FileRemoteHostStoreContractTests : RemoteHostStoreContract, IDisposable
{
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    private TunnelSettings Settings => new(Path.Combine(_home.Path, "remote", "hosts"), SshConfig: null, UserSshDirectory: Path.Combine(_home.Path, ".ssh"));

    protected override IRemoteHostStore Create() => new FileRemoteHostStore(Settings);

    protected override ControlEndpoint? PublishedOf(IRemoteHostStore store, SshHost host)
    {
        var path = Path.Combine(Settings.HostsDirectory, host.Value, FileRemoteHostStore.ControlFile);
        if (!File.Exists(path))
        {
            return null;
        }

        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = document.RootElement;
        return new ControlEndpoint(new Uri(root.GetProperty("url").GetString()!), root.GetProperty("pid").GetInt32(), root.GetProperty("epoch").GetInt64());
    }
}
