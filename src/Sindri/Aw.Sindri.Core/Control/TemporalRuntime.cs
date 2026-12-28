using Aw.Kernel;

namespace Aw.Sindri.Core.Control;

/// <summary>
/// The Temporal side 'sindri serve' keeps (engine spec §0 "Operations"): the worker it runs and the dev server it started
/// or adopted. <see cref="Stop"/> takes them down in that order: the server goes once the worker has stopped, or once
/// <see cref="WorkerStopWait"/> has run out on a worker that hangs.
/// </summary>
/// <param name="server">The dev server.</param>
/// <param name="clock">The clock the worker wait runs on.</param>
public sealed class TemporalRuntime(ITemporalServer server, TimeProvider clock)
{
    private Task _worker = Task.CompletedTask;
    private Action? _stopWorker;
    private int _waitedOut;

    /// <summary>How long <see cref="Stop"/> waits for the worker before it stops the server anyway.</summary>
    public static TimeSpan WorkerStopWait { get; } = TimeSpan.FromSeconds(5);   // the SDK worker drains in about 1.3 s; ending launched sessions can add up to 20 s to a stop, inside restart's 30 s budget

    /// <summary>Stops the worker ahead of the shutdown, so no workflow moves while the launched sessions are ended.</summary>
    public void StopWorker() => Volatile.Read(ref _stopWorker)?.Invoke();

    /// <summary>Records the worker serve runs; it stops once the shutdown is requested.</summary>
    /// <param name="worker">The worker's run, which completes once it has stopped.</param>
    /// <param name="stop">What <see cref="StopWorker"/> runs; null when only the shutdown stops this worker.</param>
    public void Track(Task worker, Action? stop = null)
    {
        ArgumentNullException.ThrowIfNull(worker);
        Volatile.Write(ref _stopWorker, stop);
        Volatile.Write(ref _worker, worker);
    }

    /// <summary>
    /// Waits for the tracked worker to stop, at most <see cref="WorkerStopWait"/>. It never throws: a worker that faulted
    /// has stopped too (the worker logs its own fault). Once one wait has run out, later waits return at once, so serve's
    /// wait and StopProcess's don't add up. Call it after the shutdown is requested: that is what stops the worker.
    /// </summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>A task that completes once the worker has stopped or the wait ran out.</returns>
    public async ValueTask WaitForWorker(CancellationToken cancellationToken)
    {
        var worker = Volatile.Read(ref _worker);
        if (worker.IsCompleted || Volatile.Read(ref _waitedOut) == 1)
        {
            return;   // stopped, or a wait already ran out on it: the bound holds once per stop, not per caller
        }

        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (await Task.WhenAny(worker, Task.Delay(WorkerStopWait, clock, wait.Token)).ConfigureAwait(false) != worker && !cancellationToken.IsCancellationRequested)
        {
            Volatile.Write(ref _waitedOut, 1);
        }

        await wait.CancelAsync().ConfigureAwait(false);   // drops the timer
    }

    /// <summary>Waits for the worker (<see cref="WaitForWorker"/>), then stops the dev server.</summary>
    /// <param name="cancellationToken">Cancels the waits.</param>
    /// <returns>Success, or why the server couldn't be stopped.</returns>
    public async ValueTask<Result<Unit>> Stop(CancellationToken cancellationToken)
    {
        await WaitForWorker(cancellationToken).ConfigureAwait(false);
        return await server.Stop(cancellationToken).ConfigureAwait(false);
    }
}
