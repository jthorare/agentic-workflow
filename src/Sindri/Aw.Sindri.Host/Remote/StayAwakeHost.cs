using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// Keeps the computer from idle sleep while its remote port is open and it is on power, so the owner's phone can reach it (issue 5561). On battery, with the port
/// closed, or with 'remote.stayAwake: false' in the profile, it holds nothing. It looks every <see cref="Every"/>, so a change is followed within that time.
/// </summary>
/// <param name="planner">Says whether to hold.</param>
/// <param name="listener">The remote port.</param>
/// <param name="guard">The system's power and sleep.</param>
/// <param name="state">Where the hold is kept.</param>
/// <param name="clock">Paces the looks.</param>
/// <param name="log">Says when it starts and stops holding.</param>
internal sealed partial class StayAwakeHost(ISleepPlanner planner, IRemoteListener listener, ISleepGuard guard, SleepHoldState state, TimeProvider clock, ILogger<StayAwakeHost> log) : BackgroundService
{
    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(30);

    private bool _noTool;

    /// <summary>One look: starts, keeps or ends the hold.</summary>
    /// <param name="cancellationToken">Stops the look.</param>
    /// <returns>The work.</returns>
    internal async Task Look(CancellationToken cancellationToken)
    {
        // why NoTool holds too: Hold() answers null there, and the missing tool is logged once
        var wanted = listener.Listening && await planner.Plan(cancellationToken).ConfigureAwait(false) is SleepPlan.KeptAwake or SleepPlan.NoTool;
        if (!wanted)
        {
            End();
            return;
        }

        if (state.Current is { Held: true })
        {
            return;
        }

        Drop();   // the tool ended by itself: ask again
        state.Current = guard.Hold();
        if (state.Current is not null)
        {
            LogHolds(log);
        }
        else if (!_noTool)
        {
            _noTool = true;
            LogNoTool(log);
        }
    }

    /// <summary>One look that never fails: keeping awake is a convenience, and an exception here would stop serve and the remote port with it.</summary>
    /// <param name="cancellationToken">Stops the look.</param>
    /// <returns>The work.</returns>
    internal async Task Tick(CancellationToken cancellationToken)
    {
        try
        {
            await Look(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)   // only serve's own stop goes up
        {
            LogFailed(log, e);
            End();   // 'remote status' then says nothing holds it awake
        }
    }

    public override void Dispose()
    {
        Drop();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every, clock);
        try
        {
            do
            {
                await Tick(stoppingToken).ConfigureAwait(false);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // serve is stopping
        }
        finally
        {
            End();
        }
    }

    // why out of the field first: 'remote status' reads it from another thread and must not meet a disposed hold
    private void Drop()
    {
        var old = state.Current;
        state.Current = null;
        old?.Dispose();
    }

    private void End()
    {
        if (state.Current is null)
        {
            return;
        }

        Drop();
        LogLetsGo(log);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "staying awake isn't working, so this computer may sleep while remote access is on; Sindri tries again in 30 seconds")]
    private static partial void LogFailed(ILogger logger, Exception e);

    [LoggerMessage(Level = LogLevel.Information, Message = "keeping this computer from idle sleep while remote access is on and it is on power (turn this off: sindri profile set remote.stayAwake false)")]
    private static partial void LogHolds(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "this computer may sleep when idle again")]
    private static partial void LogLetsGo(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "this system has no caffeinate or systemd-inhibit, so it may sleep while remote access is on")]
    private static partial void LogNoTool(ILogger logger);
}
