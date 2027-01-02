using Aw.Sindri.Core.Control;

namespace Aw.Sindri.Tests.Server;

/// <summary>A worker that keeps the servers it polled and how many of its runs overlapped.</summary>
internal sealed class CountingWorker : ITemporalWorker
{
    private readonly Lock _gate = new();
    private readonly List<TemporalEndpoint> _polled = [];
    private TaskCompletionSource _ends = new(TaskCreationOptions.RunContinuationsAsynchronously);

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
        lock (_gate)
        {
            Running--;
        }
    }
}
