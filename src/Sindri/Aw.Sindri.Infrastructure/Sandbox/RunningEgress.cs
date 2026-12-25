namespace Aw.Sindri.Infrastructure.Sandbox;

/// <summary>One launch's running listeners; disposing stops them, writes the log and removes the socket directory. Disposing twice is a no-op.</summary>
internal sealed class RunningEgress : IAsyncDisposable
{
    private static readonly TimeSpan _flushEvery = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _warnEvery = TimeSpan.FromMinutes(1);
    private readonly EgressListener _proxy;
    private readonly EgressListener? _sindri;
    internal EgressListener? Inference { get; init; }
    private readonly CancellationTokenSource _stopFlushing = new();
    private readonly Task _flushing;
    private readonly Action<string> _warn;
    private int _disposed;
    private long _lastWarn = long.MinValue;

    internal RunningEgress(string socat, string directory, EgressLog log, EgressListener proxy, EgressListener? sindri, Action<string> warn)
    {
        _warn = warn;
        Socat = socat;
        Directory = directory;
        Log = log;
        _proxy = proxy;
        _sindri = sindri;
        _flushing = Task.Run(FlushLoop, _stopFlushing.Token);
    }

    /// <summary>Gets the loopback TCP port of the proxy when it listens on TCP (macOS); 0 when it listens on the unix socket in <see cref="Directory"/>.</summary>
    public int ProxyPort => _proxy.Port;

    /// <summary>The socat to put in the init script; empty for the loopback form, which has no forwarder.</summary>
    public string Socat { get; }

    /// <summary>The launch's denial counter, flushed with the log and once more at the end; null when the launch has none.</summary>
    public DenialCounter? Denials { get; init; }

    /// <summary>The egress log.</summary>
    public EgressLog Log { get; }

    /// <summary>The short socket directory; empty for the loopback form, which has none.</summary>
    public string Directory { get; }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        try
        {
            await _stopFlushing.CancelAsync().ConfigureAwait(false);
            await _flushing.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Dispose came before the loop got a thread. Cleanup writes the last state, so nothing is lost.
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // The loop ended on a fault, or a warning callback threw; cleanup still runs and dispose does not throw.
            _warn("egress: the flush loop ended with " + e.GetType().Name);
        }
        finally
        {
            await Cleanup().ConfigureAwait(false);
        }
    }

    private async Task Cleanup()
    {
        // Every step runs and none throws: a cleanup problem must not replace the agent's real outcome.
        await Safely(() => _proxy.DisposeAsync().AsTask(), "stopping the proxy listener").ConfigureAwait(false);
        if (Inference is { } inference)
        {
            await Safely(() => inference.DisposeAsync().AsTask(), "stopping the inference listener").ConfigureAwait(false);
        }

        if (_sindri is { } sindri)
        {
            await Safely(() => sindri.DisposeAsync().AsTask(), "stopping the Sindri listener").ConfigureAwait(false);
        }

        await Safely(() =>
        {
            Log.Flush();
            return Task.CompletedTask;
        }, "writing egress.log").ConfigureAwait(false);
        await Safely(async () =>
        {
            if (Denials is { } denials)
            {
                denials.Flush();
                await denials.Publish(CancellationToken.None).ConfigureAwait(false);
            }
        }, "writing the denial counter").ConfigureAwait(false);
        _stopFlushing.Dispose();
        await Safely(() =>
        {
            if (Directory.Length > 0 && System.IO.Directory.Exists(Directory))
            {
                System.IO.Directory.Delete(Directory, recursive: true);
            }

            return Task.CompletedTask;
        }, "removing the socket directory").ConfigureAwait(false);
    }

    private async Task Safely(Func<Task> step, string what)
    {
        try
        {
            await step().ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException or OperationCanceledException)
        {
            _warn("egress: " + what + " failed: " + e.Message);
        }
    }

    private void WarnFlushFailed(Exception e)
    {
        // The first failure of a streak, then once a minute: a full disk must not print a line a second for the rest of the run.
        var now = Environment.TickCount64;
        if (_lastWarn != long.MinValue && now - _lastWarn < (long)_warnEvery.TotalMilliseconds)
        {
            return;
        }

        _lastWarn = now;
        _warn("egress: writing egress.log failed, retrying next tick: " + e.Message);
    }

    private async Task FlushLoop()
    {
        using var timer = new PeriodicTimer(_flushEvery);
        try
        {
            while (await timer.WaitForNextTickAsync(_stopFlushing.Token).ConfigureAwait(false))
            {
                try
                {
                    Log.Flush();
                    if (Denials is { } denials)
                    {
                        denials.Flush();
                        await denials.Publish(_stopFlushing.Token).ConfigureAwait(false);
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    WarnFlushFailed(e);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Dispose ends the loop and writes the last state.
        }
    }
}
