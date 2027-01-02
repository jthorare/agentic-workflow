using Aw.Sindri.Core.Control;

namespace Aw.Sindri.Tests.Server;

/// <summary>A worker that keeps the servers it polled and how many of its runs overlapped.</summary>
internal sealed class CountingWorker : ITemporalWorker
{
    private readonly Lock _gate = new();
    private readonly List<TemporalEndpoint> _polled = [];
    private TaskCompletionSource _ends = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource? _held;

    public IReadOnlyList<TemporalEndpoint> Polled { get { lock (_gate) { return [.. _polled]; } } }

    public int Running { get; private set; }

    public int MostAtOnce { get; private set; }

    /// <summary>Ends the run that polls now, as a worker that met a fatal error does.</summary>
    public void EndByItself()
    {
        lock (_gate)
        {
            _ = _ends.TrySetResult();
        }
    }

    /// <summary>Makes a cancelled run go on until <see cref="ReleaseStops"/>, as a worker whose steps are slow to end does.</summary>
    public void HoldStops()
    {
        lock (_gate)
        {
            _held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    /// <summary>Lets the held runs stop.</summary>
    public void ReleaseStops()
    {
        lock (_gate)
        {
            _ = _held?.TrySetResult();
            _held = null;
        }
    }

    public async Task Run(TemporalEndpoint endpoint, CancellationToken cancellationToken)
    {
        Task ends;
        lock (_gate)
        {
            _polled.Add(endpoint);
            MostAtOnce = Math.Max(MostAtOnce, ++Running);
            _ends = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            ends = _ends.Task;
        }

        await ends.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        Task held;
        lock (_gate)
        {
            held = _held?.Task ?? Task.CompletedTask;
        }

        await held.ConfigureAwait(false);
        lock (_gate)
        {
            Running--;
        }
    }
}
