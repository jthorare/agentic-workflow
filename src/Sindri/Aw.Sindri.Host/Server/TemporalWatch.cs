using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Host.Server;

/// <summary>
/// Keeps the Temporal dev server and the worker up while serve runs (issue 7652). The server is a process of its own, so serve gets no signal when it dies: the
/// watch looks every second. When the server is gone, or the worker ended by itself, it stops the worker first, because the SDK polls a refused port without an end. It then takes the server out of
/// control.json, which makes every other Temporal client of this process refuse at once, and brings the server back: after 1 s, then 2 s, 4 s and so on up to
/// 60 s between two tries, for as long as serve runs. Only a server that stayed up for 60 s starts the count again, so one that dies right after each start waits the longest time too.
/// </summary>
internal sealed partial class TemporalWatch(ITemporalServer server, ITemporalWorker worker, EndpointRecord record, HeldLease held, TimeProvider clock, ILogger<TemporalWatch> log)
{
    /// <summary>How often the watch looks at the server.</summary>
    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    /// <summary>The longest wait between two starts, and how long a server must stay up before an outage counts as over.</summary>
    internal static readonly TimeSpan Longest = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan _slowDrain = TimeSpan.FromSeconds(30);

    private int _tries;   // the starts of this outage
    private bool _saidWhy;   // this outage already logged why a start failed

    /// <summary>Runs the worker on <paramref name="endpoint"/>, and on each server that replaces it, until <paramref name="stopping"/> is cancelled.</summary>
    /// <param name="endpoint">The dev server serve started or adopted.</param>
    /// <param name="pid">This process, which control.json names.</param>
    /// <param name="stopping">Stops the worker and the watch.</param>
    /// <returns>Completes once the worker has stopped; it never throws for a stop.</returns>
    public async Task Run(TemporalEndpoint endpoint, int pid, CancellationToken stopping)
    {
        try
        {
            while (true)
            {
                var started = clock.GetTimestamp();
                var gone = await WorkWhileUp(endpoint, stopping).ConfigureAwait(false);
                if (clock.GetElapsedTime(started) >= Longest)
                {
                    (_tries, _saidWhy) = (0, false);
                }

                if (_tries == 0)
                {
                    LogDown(log, gone ? "The Temporal server" : "The Temporal worker", endpoint.Pid, endpoint.Port);   // once per outage
                }

                if (gone)
                {
                    await Record(pid, temporal: null).ConfigureAwait(false);
                }

                endpoint = await BringBack(stopping).ConfigureAwait(false);
                await Record(pid, endpoint).ConfigureAwait(false);
                LogBack(log, endpoint.Pid, endpoint.Port, _tries);
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            // serve is stopping
        }
    }

    /// <summary>The wait before the start that follows <paramref name="tries"/> earlier ones of the same outage.</summary>
    /// <param name="tries">The starts so far.</param>
    /// <returns>1 s, doubled for each, at most <see cref="Longest"/>.</returns>
    internal static TimeSpan Wait(int tries) => tries >= 6 ? Longest : TimeSpan.FromSeconds(1 << tries);

    /// <summary>Polls until the server is gone (true) or the worker ended by itself (false); the worker has stopped when this returns or throws.</summary>
    private async Task<bool> WorkWhileUp(TemporalEndpoint endpoint, CancellationToken stopping)
    {
        using var working = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        var polling = worker.Run(endpoint, working.Token);
        try
        {
            while (true)
            {
                _ = await Task.WhenAny(polling, Task.Delay(Every, clock, working.Token)).ConfigureAwait(false);
                stopping.ThrowIfCancellationRequested();
                if (!await server.Listens(endpoint, stopping).ConfigureAwait(false))
                {
                    return true;
                }

                if (polling.IsCompleted)
                {
                    return false;
                }
            }
        }
        finally
        {
            await working.CancelAsync().ConfigureAwait(false);
            await Drained(polling).ConfigureAwait(false);
        }
    }

    /// <summary>Waits for the worker to stop, however long it takes: a new worker beside one whose steps still run would take their command receipts for lost ones.</summary>
    private async Task Drained(Task polling)
    {
        using var waiting = new CancellationTokenSource();
        if (await Task.WhenAny(polling, Task.Delay(_slowDrain, clock, waiting.Token)).ConfigureAwait(false) != polling)
        {
            LogDraining(log, _slowDrain.TotalSeconds);
        }

        await waiting.CancelAsync().ConfigureAwait(false);   // drops the timer
        await polling.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);   // the worker logs its own fault
    }

    private async Task<TemporalEndpoint> BringBack(CancellationToken stopping)
    {
        while (true)
        {
            await Task.Delay(Wait(_tries), clock, stopping).ConfigureAwait(false);
            await held.WhenResumed(stopping).ConfigureAwait(false);   // without the lease another serve may own the database
            _tries++;
            var started = await server.Ensure(stopping).ConfigureAwait(false);
            if (started.IsSuccess)
            {
                return started.Value;
            }

            if (!_saidWhy)
            {
                _saidWhy = true;
                LogNotBack(log, started.Error.Code, started.Error.Message, Longest.TotalSeconds);   // once: the next failures say the same
            }
        }
    }

    private async Task Record(int pid, TemporalEndpoint? temporal)
    {
        var written = await record.Change(pid, e => e with { Temporal = temporal }).ConfigureAwait(false);
        if (written.IsError)
        {
            LogRecord(log, written.Error.Code, written.Error.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{What} (pid {Pid}, port {Port}) stopped while serve runs; starting it again, and no workflow moves until then")]
    private static partial void LogDown(ILogger logger, string what, int pid, int port);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Code} {Detail}; trying again, at most {Seconds} s apart")]
    private static partial void LogNotBack(ILogger logger, string code, string detail, double seconds);

    [LoggerMessage(Level = LogLevel.Information, Message = "the Temporal server runs again (pid {Pid}, port {Port}, start {Tries} of this outage)")]
    private static partial void LogBack(ILogger logger, int pid, int port, int tries);

    [LoggerMessage(Level = LogLevel.Warning, Message = "the Temporal worker has not stopped after {Seconds} s; the server starts again once it has")]
    private static partial void LogDraining(ILogger logger, double seconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Code} {Detail}; control.json doesn't name the Temporal server that runs now")]
    private static partial void LogRecord(ILogger logger, string code, string detail);
}
