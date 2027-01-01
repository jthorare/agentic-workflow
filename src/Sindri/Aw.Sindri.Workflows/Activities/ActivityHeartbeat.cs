using Temporalio.Activities;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>
/// Sends periodic Temporal activity heartbeats while a long-running block executes (for example 'meta_gate_run', up to 55 minutes),
/// so workflow cancellation reaches <see cref="ActivityExecutionContext.CancellationToken"/> and kills the subprocess.
/// </summary>
internal static class ActivityHeartbeat
{
    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(15);

    internal static async Task<T> Run<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancel, TimeProvider? clock = null)
    {
        var activity = ActivityExecutionContext.Current;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var heartbeats = Beat(activity, clock ?? TimeProvider.System, stop.Token);
        try
        {
            return await work(cancel).ConfigureAwait(false);
        }
        finally
        {
#pragma warning disable RS0030 // why: activity code, not workflow code: it runs on the thread pool anyway
            await stop.CancelAsync().ConfigureAwait(false);
#pragma warning restore RS0030
            await heartbeats.ConfigureAwait(false);
        }
    }

    private static async Task Beat(ActivityExecutionContext activity, TimeProvider clock, CancellationToken stop)
    {
        using var timer = new PeriodicTimer(_interval, clock);
        try
        {
            while (await timer.WaitForNextTickAsync(stop).ConfigureAwait(false))
            {
                activity.Heartbeat();
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // why: normal exit when the block finishes or the activity is cancelled
        }
    }
}
