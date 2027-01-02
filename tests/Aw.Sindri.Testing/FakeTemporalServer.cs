using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;

namespace Aw.Sindri.Testing;

/// <summary>
/// The Temporal dev server in memory: <see cref="Ensure"/> "starts" one (a new pid each time it has to) or adopts the
/// running one, <see cref="Stop"/> takes it down, <see cref="Inspect"/> reports it ready at the pin.
/// </summary>
public sealed class FakeTemporalServer : ITemporalServer
{
    /// <summary>The version this fake's binary reports and pins.</summary>
    public const string Pin = "1.9.1";

    private int _nextPid = 7000;
    private volatile TemporalEndpoint? _running;
    private volatile int _refused;
    private volatile int _ensures;
    private Exception? _listenFailure;

    /// <summary>The running server, or null.</summary>
    public TemporalEndpoint? Running => _running;

    /// <summary>How many servers <see cref="Ensure"/> started (an adopted one isn't counted).</summary>
    public int Starts { get; private set; }

    /// <summary>How many times <see cref="Stop"/> was called.</summary>
    public int Stops { get; private set; }

    /// <summary>When set, <see cref="Ensure"/> fails with it (and starts nothing).</summary>
    public Error? StartFailure { get; set; }

    /// <summary>How many times <see cref="Ensure"/> was called.</summary>
    public int Ensures => _ensures;

    /// <summary>When set, the next <see cref="Listens"/> throws it, once.</summary>
    public Exception? ListenFailure
    {
        get => _listenFailure;
        set => _ = Interlocked.Exchange(ref _listenFailure, value);
    }

    /// <summary>How many calls of <see cref="Ensure"/> failed with <see cref="StartFailure"/>.</summary>
    public int Refused => _refused;

    /// <summary>When set, a server <see cref="Ensure"/> starts is gone at once: the call succeeds, <see cref="Running"/> stays null.</summary>
    public bool DiesAtOnce { get; set; }

    /// <summary>Takes the server down as a crash does: <see cref="Stops"/> doesn't change.</summary>
    public void Die() => _running = null;

    /// <inheritdoc/>
    public ValueTask<Result<TemporalEndpoint>> Ensure(CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _ensures);
        if (StartFailure is { } failure)
        {
            _ = Interlocked.Increment(ref _refused);
            return ValueTask.FromResult<Result<TemporalEndpoint>>(failure);
        }

        var server = _running;
        if (server is null)
        {
            Starts++;
            _nextPid++;
            server = new TemporalEndpoint(_nextPid, 17233, 18233);
            _running = DiesAtOnce ? null : server;
        }

        return ValueTask.FromResult<Result<TemporalEndpoint>>(server);
    }

    /// <inheritdoc/>
    public ValueTask<bool> Listens(TemporalEndpoint endpoint, CancellationToken cancellationToken) =>
        Interlocked.Exchange(ref _listenFailure, value: null) is { } failure ? throw failure : ValueTask.FromResult(_running == endpoint);

    /// <summary>Runs as <see cref="Stop"/> begins, before the server goes.</summary>
    public Action? BeforeStop { get; set; }

    /// <summary>The token the last <see cref="Stop"/> was called with.</summary>
    public CancellationToken? StoppedWith { get; private set; }

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Stop(CancellationToken cancellationToken)
    {
        StoppedWith = cancellationToken;
        BeforeStop?.Invoke();
        Stops++;
        _running = null;
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }

    /// <inheritdoc/>
    public ValueTask<TemporalFacts> Inspect(CancellationToken cancellationToken) => ValueTask.FromResult(Running is { } running
        ? new TemporalFacts(running, Pin, Pin, Reachable: true, NamespacePresent: true, Problem: null)
        : new TemporalFacts(Running: null, Pin, Version: null, Reachable: false, NamespacePresent: false, Problem: null));

    /// <summary>A start that fails as the adapter does when the binary is missing.</summary>
    /// <returns>The error.</returns>
    public static Error MissingBinary() =>
        SindriErrors.StartFailed.With("the pinned temporal CLI 1.9.1 isn't installed (fix: scripts/binaries-lock.sh fetch temporal)");
}
