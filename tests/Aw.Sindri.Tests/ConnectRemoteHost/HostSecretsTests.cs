using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Host.RemoteLink;
using Aw.Sindri.Testing.Tunnel;

namespace Aw.Sindri.Tests.ConnectRemoteHost;

[Trait("Lane", "unit")]
public sealed class HostSecretsTests
{
    [Theory]
    [InlineData("ssh-ed25519", null)]
    [InlineData("", null)]
    [InlineData("ssh-ed25519 made-up", "not an install")]
    public async Task A_written_identity_that_cannot_be_read_is_never_a_new_host(string hostKey, string? install)
    {
        var host = SshHost.Parse("studio").Value;
        var entry = new RemoteHostEntry(host.ToString(), TunnelPhase.Connecting, KnownInstants.Epoch) { HostKey = hostKey, Install = install };
        var secrets = new HostSecrets(new HostRecord(new InMemoryRemoteHostStore(), host, entry), TimeProvider.System);

        var stored = await secrets.Load(ComputerId.Create("studio").Value, TestContext.Current.CancellationToken);

        Assert.Equal(StoredLink.Unreadable, stored);
    }
}
