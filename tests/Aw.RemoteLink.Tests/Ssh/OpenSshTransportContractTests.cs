using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;

namespace Aw.RemoteLink.Tests.Ssh;

/// <summary>Holds the ssh program to the same transport contract, against a scratch ssh server.</summary>
[Collection(RealSsh.Name), Lane(TestLane.Heavy)]
public sealed class OpenSshTransportContractTests : SshTransportContract, IAsyncLifetime
{
    private readonly EnclaveKey _unused = new();
    private ScratchSshd? _server;
    private OwnSsh? _own;

    protected override SshEndpoint Reachable => _own!.Endpoint;

    protected override SshEndpoint Refusing { get; } = new("127.0.0.1", ScratchSshd.FreePort(), Environment.UserName);

    protected override SshSignIn GoodSignIn => SshSignIn.WithKey(_unused);

    // The keys are ssh's own here, so the refused key comes from the person's config.
    protected override SshSignIn RefusedKey
    {
        get
        {
            _own!.Use("stranger");
            return GoodSignIn;
        }
    }

    protected override string EchoCommand => "printf '%s' \"$HOME\"";

    protected override string ExpectedStdout => _server!.Home;

    protected override int RemotePort { get; } = ScratchSshd.FreePort();

    public async ValueTask InitializeAsync()
    {
        _server = await ScratchSshd.Start(_unused);
        _own = new OwnSsh(_server);
    }

    public ValueTask DisposeAsync()
    {
        _own?.Dispose();
        _server?.Dispose();
        _unused.Dispose();
        return ValueTask.CompletedTask;
    }

    protected override ISshTransport Create() => _own!.Transport;

    protected override ValueTask DropFarEnd(ISshSession session)
    {
        _server!.Cut();
        return ValueTask.CompletedTask;
    }
}
