using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;

namespace Aw.RemoteLink.Tests.Support;

/// <summary>Binds the transport contract to the fake, so the fake is held to what the real adapter will be held to.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeSshTransportContractTests : SshTransportContract
{
    private readonly FakeComputer _computer = new();
    private readonly FakeKeySigner _signer = new("contract");
    private readonly FakeStepGate _gate = new();

    public FakeSshTransportContractTests()
    {
        _computer.AuthorizedKeys = $"{_signer.Algorithm} {_signer.Base64} x\n";
    }

    protected override SshEndpoint Reachable => new("fake.local", 22, "joi");

    protected override SshEndpoint Refusing => new("fake.local", FakeComputer.ClosedPort, "joi");

    protected override SshSignIn GoodSignIn => SshSignIn.WithKey(_signer);

    protected override SshSignIn RefusedKey => SshSignIn.WithKey(new FakeKeySigner("stranger"));

    protected override string EchoCommand => SindriCommands.Status;

    protected override string ExpectedStdout => _computer.StatusRun().Stdout.Trim();

    protected override int RemotePort => _computer.RemotePort;

    protected override ISshTransport Create() => new FakeSshTransport(_computer, _gate);

    protected override ValueTask DropFarEnd(ISshSession session)
    {
        ((FakeSshSession)session).Drop();
        return ValueTask.CompletedTask;
    }
}
