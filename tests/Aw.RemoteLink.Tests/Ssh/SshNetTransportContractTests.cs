using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Infrastructure.Ssh;
using Aw.RemoteLink.Testing;

namespace Aw.RemoteLink.Tests.Ssh;

/// <summary>Holds the SSH.NET adapter to the transport contract, against a scratch ssh server.</summary>
[Collection(RealSsh.Name), Lane(TestLane.Heavy)]
public sealed class SshNetTransportContractTests : SshTransportContract, IAsyncLifetime
{
    private readonly EnclaveKey _key = new();
    private readonly EnclaveKey _stranger = new();
    private ScratchSshd? _server;

    protected override SshEndpoint Reachable => new("127.0.0.1", _server!.Port, Environment.UserName);

    protected override SshEndpoint Refusing { get; } = new("127.0.0.1", ScratchSshd.FreePort(), Environment.UserName);

    protected override SshSignIn GoodSignIn => SshSignIn.WithKey(_key);

    protected override SshSignIn RefusedKey => SshSignIn.WithKey(_stranger);

    protected override string EchoCommand => "printf '%s' \"$HOME\"";

    protected override string ExpectedStdout => _server!.Home;

    protected override int RemotePort { get; } = ScratchSshd.FreePort();

    public async ValueTask InitializeAsync() => _server = await ScratchSshd.Start(_key);

    public ValueTask DisposeAsync()
    {
        _server?.Dispose();
        _key.Dispose();
        _stranger.Dispose();
        return ValueTask.CompletedTask;
    }

    protected override ISshTransport Create() => new SshNetTransport(TimeProvider.System);

    protected override ValueTask DropFarEnd(ISshSession session)
    {
        _server!.Cut();
        return ValueTask.CompletedTask;
    }
}
