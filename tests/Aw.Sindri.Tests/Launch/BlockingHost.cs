using Aw.Sindri.Core.Launch;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A tmux host whose first start waits until the test lets it go, and whose stop can be made to fail and leave the session there.</summary>
internal sealed class BlockingHost(FakeSessionHost inner) : ISessionHost
{
    private int _starts;

    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>True makes every stop fail and keep its session.</summary>
    public bool StopFails { get; set; }

    /// <summary>True makes the host answer "can't tell" to every question about a session, as tmux does at a timeout.</summary>
    public bool NoAnswer { get; set; }

    public HostKind Kind => inner.Kind;

    public async ValueTask<Kernel.Result<HostRef>> Start(HostSession session, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (Interlocked.Increment(ref _starts) == 1)
        {
            _ = Entered.TrySetResult();
            await Release.Task.ConfigureAwait(false);   // ignores the token, as a tmux call that has already been made does
        }

        return await inner.Start(session, timeout, CancellationToken.None).ConfigureAwait(false);
    }

    public ValueTask<Kernel.Result<Kernel.Unit>> Stop(HostRef host, CancellationToken cancellationToken) =>
        StopFails ? ValueTask.FromResult<Kernel.Result<Kernel.Unit>>(Kernel.KernelErrors.Conflict.With("tmux did not answer (fixture)")) : inner.Stop(host, cancellationToken);

    public ValueTask<bool> Exists(HostRef host, CancellationToken cancellationToken) => inner.Exists(host, cancellationToken);

    public ValueTask<bool?> Presence(HostRef host, CancellationToken cancellationToken) => inner.Presence(host, cancellationToken);

    public ValueTask<bool?> PresenceOrNoHost(HostRef host, CancellationToken cancellationToken) => NoAnswer ? ValueTask.FromResult<bool?>(null) : inner.PresenceOrNoHost(host, cancellationToken);

    public ValueTask<int> AttachedClients(HostRef host, CancellationToken cancellationToken) => inner.AttachedClients(host, cancellationToken);

    public IReadOnlyList<string> AttachArgv(HostRef host) => inner.AttachArgv(host);

    public ValueTask<HostFacts> Probe(CancellationToken cancellationToken) => inner.Probe(cancellationToken);
}
