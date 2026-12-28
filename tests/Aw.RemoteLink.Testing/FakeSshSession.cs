using Aw.Kernel;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Testing;

/// <summary>A session of the fake transport. It acts out the computer's shell for the fixed commands the link runs, and no other.</summary>
public sealed class FakeSshSession(FakeSshTransport transport, FakeComputer computer, FakeStepGate gate) : ISshSession
{
    private readonly TaskCompletionSource<string> _dropped = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <inheritdoc />
    public Task<string> Dropped(CancellationToken cancellationToken) => _dropped.Task.WaitAsync(cancellationToken);

    /// <summary>Gets or sets what runs as the dispose starts, on the thread that starts it: a test's way to act between two steps of the link.</summary>
    public Action? OnDispose { get; set; }

    /// <summary>Gets a value indicating whether a dispose was started.</summary>
    public bool Disposed { get; private set; }

    /// <summary>Kills the link as the far end would: <see cref="Dropped(CancellationToken)"/> completes and later calls fail.</summary>
    /// <param name="reason">What the library would say.</param>
    public void Drop(string reason = "connection reset by peer") => _ = _dropped.TrySetResult(reason);

    /// <inheritdoc />
    public async ValueTask<SshRun> Run(string command, TimeSpan limit, CancellationToken cancellationToken)
    {
        await gate.Pass(FakeStep.Run, cancellationToken).ConfigureAwait(false);
        transport.LogCommand(command);
        return _dropped.Task.IsCompleted ? new SshRun(-1, string.Empty, "connection lost", TimedOut: true) : Interpret(command);
    }

    /// <inheritdoc />
    public async ValueTask<Result<ISshForward>> Forward(int remotePort, CancellationToken cancellationToken)
    {
        await gate.Pass(FakeStep.Forward, cancellationToken).ConfigureAwait(false);
        if (_dropped.Task.IsCompleted)
        {
            return RemoteLinkErrors.ForwardFailed.With("connection lost");
        }

        if (computer.RefuseForward)
        {
            return RemoteLinkErrors.ForwardRefused.With("administratively prohibited");
        }

        return transport.NewForward(remotePort);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Disposed = true;
        transport.CountSessionDisposed();
        OnDispose?.Invoke();
        return transport.HangOnDispose ? new ValueTask(new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously).Task) : new ValueTask(transport.HoldDispose ?? Task.CompletedTask);
    }

    // Only the fixed command strings are understood. Anything else is a test failure the link would never cause.
    private SshRun Interpret(string command)
    {
        if (command == SindriCommands.Status)
        {
            return computer.StatusRun();
        }

        if (command == SindriCommands.Pair)
        {
            return computer.PairRun();
        }

        if (command == SindriCommands.Start)
        {
            return Start();
        }

        return AuthorizedKeysCommands.ReadInstall(command) is { } line
            ? Install(line)
            : AuthorizedKeysCommands.ReadRemove(command) is { } mine ? Remove(KeyLineParts.ReadStrict(mine).Value.Marker ?? string.Empty) : new SshRun(2, string.Empty, "fake shell: unknown command");
    }

    private SshRun Start()
    {
        if (!computer.SindriInstalled)
        {
            return new SshRun(127, string.Empty, "sh: sindri: not found");
        }

        if (computer.StartError is { } error)
        {
            return new SshRun(1, string.Empty, error);
        }

        computer.SindriRunning = true;
        return new SshRun(0, string.Empty, string.Empty);
    }

    private SshRun Install(string line)
    {
        var parts = KeyLineParts.ReadStrict(line);
        var change = parts.IsError ? null : AuthorizedKeysEdit.Add(computer.AuthorizedKeys, line, parts.Value.Marker ?? string.Empty);
        if (change is not { IsSuccess: true })
        {
            return new SshRun(1, string.Empty, "fake shell: the key line is not valid");
        }

        computer.AuthorizedKeys = change.Value.Text;
        return new SshRun(0, change.Value.Changed ? "added" : "present", string.Empty);
    }

    private SshRun Remove(string marker)
    {
        var change = AuthorizedKeysEdit.Remove(computer.AuthorizedKeys ?? string.Empty, marker);
        if (change.IsError)
        {
            return new SshRun(1, string.Empty, "fake shell: the marker is not valid");
        }

        if (change.Value.Changed)
        {
            computer.AuthorizedKeys = change.Value.Text;
        }

        return new SshRun(0, change.Value.Changed ? "removed" : "none", string.Empty);
    }
}
