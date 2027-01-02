using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Host.Server;

/// <summary>
/// Keeps the Temporal dev server and the worker up while serve runs (issue 7652). The server is a process of its own, so serve gets no signal when it
/// dies: the watch looks every second. When the server is gone, it cancels the worker, because the SDK polls a refused port without an end, takes the
/// server out of control.json at once, which makes every other Temporal client of this process refuse, and brings the server back without waiting for
/// the worker to drain: a step that waits for a live server would otherwise block the start for good. A new worker starts only once the old one has
/// stopped. A worker that ended by itself runs again on the same server, which isn't touched. Both wait 1 s, then 2 s, 4 s and so on up to 60 s
/// between two tries, for as long as serve runs. Only a server that stayed up for 60 s starts the count again, so one that dies right after each
/// start waits the longest time too.
/// </summary>
internal sealed partial class TemporalWatch(
    ITemporalServer server, ITemporalWorker worker, EndpointRecord record, HeldLease held, TimeProvider clock, ILogger<TemporalWatch> log)
{
    /// <summary>How often the watch looks at the server.</summary>
    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    /// <summary>The longest wait between two tries, and how long a server must stay up before an outage counts as over.</summary>
    internal static readonly TimeSpan Longest = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan _slowDrain = TimeSpan.FromSeconds(30);

    private Task _worker = Task.CompletedTask;   // the last worker, which completes once it has stopped
    private CancellationTokenSource? _working;   // cancels it; null once it was cancelled
    private int _tries;       // the tries of this outage
    private bool _saidWhy;    // this outage already logged why a start failed
    private bool _saidThrew;  // this outage already logged what threw
    private bool _saidServerDown;   // this outage already logged that the server stopped
    private bool _saidWorkerDown;   // this outage already logged that the worker stopped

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
                try
                {
                    endpoint = await Recover(endpoint, pid, stopping).ConfigureAwait(false);
                }
                catch (Exception e) when (!stopping.IsCancellationRequested) // boundary: a watch that ended silently would leave a dead server for good
                {
                    await AfterFailure(e, stopping).ConfigureAwait(false);
                }
            }
        }
        catch (Exception) when (stopping.IsCancellationRequested)
        {
            // serve is stopping
        }
        finally
        {
            Retire();
            await _worker.ConfigureAwait(false);   // never throws: Drained suppresses the worker's fault
        }
    }

    /// <summary>The wait before the try that follows <paramref name="tries"/> earlier ones of the same outage.</summary>
    /// <param name="tries">The tries so far.</param>
    /// <returns>1 s, doubled for each, at most <see cref="Longest"/>.</returns>
    internal static TimeSpan Wait(int tries) => tries >= 6 ? Longest : TimeSpan.FromSeconds(1 << tries);

    /// <summary>Watches until the server or the worker stops, then answers the server to run the next worker on.</summary>
    private async Task<TemporalEndpoint> Recover(TemporalEndpoint endpoint, int pid, CancellationToken stopping)
    {
        var gone = await WatchUntilDown(endpoint, stopping).ConfigureAwait(false);
        Retire();
        return gone
            ? await ReplaceServer(endpoint, pid, stopping).ConfigureAwait(false)
            : await RestartWorker(endpoint, stopping).ConfigureAwait(false);
    }

    /// <summary>
    /// Starts a worker once the one before has stopped, and looks at the server each second until it is gone (true) or that worker ended by itself (false). The
    /// server is looked at while the old worker drains too.
    /// </summary>
    private async Task<bool> WatchUntilDown(TemporalEndpoint endpoint, CancellationToken stopping)
    {
        var up = clock.GetTimestamp();
        using var looking = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        try
        {
            var started = false;
            while (true)
            {
                stopping.ThrowIfCancellationRequested();
                if (!await server.Listens(endpoint, stopping).ConfigureAwait(false))
                {
                    return true;
                }

                if (_worker.IsCompleted)
                {
                    if (started)
                    {
                        return false;
                    }

                    Start(endpoint, stopping);
                    started = true;
                }

                _ = await Task.WhenAny(_worker, Task.Delay(Every, clock, looking.Token)).ConfigureAwait(false);
            }
        }
        finally
        {
            if (clock.GetElapsedTime(up) >= Longest)   // here, so the drain that may follow doesn't count as time up
            {
                (_tries, _saidWhy, _saidThrew, _saidServerDown, _saidWorkerDown) = (0, false, false, false, false);
            }

            await looking.CancelAsync().ConfigureAwait(false);   // drops the timer
        }
    }

    private void Start(TemporalEndpoint endpoint, CancellationToken stopping)
    {
        _working = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        _worker = worker.Run(endpoint, _working.Token);
    }

    /// <summary>Cancels the worker and doesn't wait: <see cref="_worker"/> completes once it has stopped.</summary>
    private void Retire()
    {
        if (_working is { } working)
        {
            _working = null;
            _worker = Drained(_worker, working.CancelAsync(), working);
        }
    }

    /// <summary>
    /// Waits for a cancelled worker to stop, however long it takes: a new worker beside one whose steps still run would take their command receipts
    /// for lost ones.
    /// </summary>
    private async Task Drained(Task polling, Task cancelling, CancellationTokenSource working)
    {
        using var waiting = new CancellationTokenSource();
        if (await Task.WhenAny(polling, Task.Delay(_slowDrain, clock, waiting.Token)).ConfigureAwait(false) != polling)
        {
            LogDraining(log, _slowDrain.TotalSeconds);
        }

        await waiting.CancelAsync().ConfigureAwait(false);   // drops the timer
        await polling.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);   // the worker logs its own fault
        await cancelling.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        working.Dispose();   // the worker that used its token has stopped
    }

    private async Task<TemporalEndpoint> ReplaceServer(TemporalEndpoint gone, int pid, CancellationToken stopping)
    {
        if (!_saidServerDown)
        {
            _saidServerDown = true;
            LogServerDown(log, gone.Pid, gone.Port);
        }

        await Record(pid, temporal: null).ConfigureAwait(false);
        var next = await BringBack(stopping).ConfigureAwait(false);
        await Record(pid, next).ConfigureAwait(false);
        LogServerBack(log, next.Pid, next.Port, _tries);
        return next;
    }

    /// <summary>Waits before the worker runs again. The server answers, so nothing is done to it: the adopt probe of a start would kill a slow one.</summary>
    private async Task<TemporalEndpoint> RestartWorker(TemporalEndpoint endpoint, CancellationToken stopping)
    {
        if (!_saidWorkerDown)
        {
            _saidWorkerDown = true;
            LogWorkerDown(log, endpoint.Pid, endpoint.Port);
        }

        await BackOff(stopping).ConfigureAwait(false);
        LogWorkerBack(log, endpoint.Pid, endpoint.Port, _tries);
        return endpoint;
    }

    private async Task<TemporalEndpoint> BringBack(CancellationToken stopping)
    {
        while (true)
        {
            await BackOff(stopping).ConfigureAwait(false);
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

    private async Task AfterFailure(Exception error, CancellationToken stopping)
    {
        if (!_saidThrew)
        {
            _saidThrew = true;
            LogThrew(log, error, error.GetType().Name, error.Message);
        }

        Retire();   // the next look starts a worker only once this one has stopped
        await BackOff(stopping).ConfigureAwait(false);
    }

    /// <summary>The wait before a try, which also waits for the lease: without it another serve may own the database.</summary>
    private async Task BackOff(CancellationToken stopping)
    {
        await Task.Delay(Wait(_tries), clock, stopping).ConfigureAwait(false);
        await held.WhenResumed(stopping).ConfigureAwait(false);
        _tries++;
    }

    private async Task Record(int pid, TemporalEndpoint? temporal)
    {
        var written = await record.Change(pid, e => e with { Temporal = temporal }).ConfigureAwait(false);
        if (written.IsError)
        {
            LogRecord(log, written.Error.Code, written.Error.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "The Temporal server (pid {Pid}, port {Port}) stopped while serve runs; starting it again, and no workflow moves until then")]
    private static partial void LogServerDown(ILogger logger, int pid, int port);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "The Temporal worker stopped while its server (pid {Pid}, port {Port}) still answers; running it again, and no workflow moves until then")]
    private static partial void LogWorkerDown(ILogger logger, int pid, int port);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Code} {Detail}; trying again, at most {Seconds} s apart")]
    private static partial void LogNotBack(ILogger logger, string code, string detail, double seconds);

    [LoggerMessage(Level = LogLevel.Information, Message = "the Temporal server runs again (pid {Pid}, port {Port}, try {Tries} of this outage)")]
    private static partial void LogServerBack(ILogger logger, int pid, int port, int tries);

    [LoggerMessage(Level = LogLevel.Information, Message = "the Temporal worker runs again (server pid {Pid}, port {Port}, try {Tries} of this outage)")]
    private static partial void LogWorkerBack(ILogger logger, int pid, int port, int tries);

    [LoggerMessage(Level = LogLevel.Warning, Message = "the Temporal worker has not stopped after {Seconds} s; a new one starts once it has")]
    private static partial void LogDraining(ILogger logger, double seconds);

    [LoggerMessage(Level = LogLevel.Error, Message = "the Temporal watch failed with {Kind}: {Problem}; it goes on")]
    private static partial void LogThrew(ILogger logger, Exception error, string kind, string problem);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Code} {Detail}; control.json doesn't name the Temporal server that runs now")]
    private static partial void LogRecord(ILogger logger, string code, string detail);
}
