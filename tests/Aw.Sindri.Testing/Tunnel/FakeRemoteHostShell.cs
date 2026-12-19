using Aw.Kernel;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Testing.Tunnel;

/// <summary>ssh as a script: each answer is a settable member, each call is recorded, and every forward it "starts" is kept for the test to end or inspect.</summary>
public sealed class FakeRemoteHostShell : IRemoteHostShell
{
    private int _nextPid = 4000;

    /// <summary>Gets or sets what 'ssh -G' answers.</summary>
    public Result<SshResolved> Resolved { get; set; } = new SshResolved("box.example", "joi", 22);

    /// <summary>Gets or sets what 'sindri remote status --json' on the host answers.</summary>
    public Result<HostRemoteState> State { get; set; } = new HostRemoteState(Enabled: true, Running: true, Listening: true, RemotePort: 7411, Install: FakeTunnelLink.Install);

    /// <summary>Gets or sets what 'sindri remote pair --json' on the host answers.</summary>
    public Result<PairCode> Code { get; set; } = new PairCode("ABCDE-FGHJK-MNPQR-STVWX-YZ0123");

    /// <summary>Gets or sets the error starting ssh ends with, or null to start one.</summary>
    public Error? OpenError { get; set; }

    /// <summary>Gets or sets what runs right after a forward starts (a test cancels here, to land between the start and the first wait).</summary>
    public Action? OnOpen { get; set; }

    /// <summary>Gets every forward started, oldest first.</summary>
    public List<FakeTunnelProcess> Opened { get; } = [];

    /// <summary>Gets the ports of every forward started, oldest first.</summary>
    public List<TunnelPorts> Forwards { get; } = [];

    /// <summary>Gets how many times the host was asked for its state.</summary>
    public int StatusCalls { get; private set; }

    /// <summary>Gets how many pair codes the host was asked for.</summary>
    public int PairCalls { get; private set; }

    /// <inheritdoc />
    public ValueTask<Result<SshResolved>> Resolve(SshHost host, CancellationToken cancellationToken) => ValueTask.FromResult(Resolved);

    /// <inheritdoc />
    public ValueTask<Result<HostRemoteState>> Status(SshHost host, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        StatusCalls++;
        return ValueTask.FromResult(State);
    }

    /// <inheritdoc />
    public ValueTask<Result<PairCode>> Pair(SshHost host, CancellationToken cancellationToken)
    {
        PairCalls++;
        return ValueTask.FromResult(Code);
    }

    /// <inheritdoc />
    public Result<ITunnelProcess> Open(SshHost host, TunnelPorts ports)
    {
        if (OpenError is { } error)
        {
            return error;
        }

        var process = new FakeTunnelProcess(new ProcessMark(_nextPid++, KnownMark.Started));
        Opened.Add(process);
        Forwards.Add(ports);
        OnOpen?.Invoke();
        return process;
    }
}
