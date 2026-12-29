using Aw.Sindri.Core;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Mate;

namespace Aw.Sindri.Host.Server;

/// <summary>
/// Brings the Centralized Mate back after a control plane restart and keeps its record current (issue 5966). Once the process holds the lease and the
/// session collector has made its first pass (or 20 s went by), it asks <see cref="MateKeeper.Recover"/> once; a forwarder that can't listen yet, or a Rex or tmux that
/// does not answer, is asked again a few times, and any other failure is logged and left for 'sindri mate restart'. After that it looks every 30 s (<see cref="MateKeeper.Observe"/>).
/// That look also lets another agent go on when the Mate is at its usage limit (issue 5696).
/// It never starts a Mate that was not running: a Mate the owner ended stays ended.
/// </summary>
internal sealed partial class MateHost(IServiceScopeFactory scopes, HeldLease held, ISessionSnapshot snapshot, MateStarts starts, TimeProvider clock, ILogger<MateHost> log) : BackgroundService
{
    private const int FirstPassSeconds = 20;
    private const int RecoverTries = 5;
    private static readonly TimeSpan _second = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _retry = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan _look = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _soon = TimeSpan.FromSeconds(3);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await FirstPass(stoppingToken).ConfigureAwait(false);
            await Recover(stoppingToken).ConfigureAwait(false);
            while (!stoppingToken.IsCancellationRequested)
            {
                await UntilTheNextLook(stoppingToken).ConfigureAwait(false);
                if (held.Current is not null)
                {
                    await Look(stoppingToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutting down
        }
    }

    // 30 s, or a few seconds while a switch waits for the running answer to end (issue 5696)
    private async Task UntilTheNextLook(CancellationToken ct)
    {
        for (var waited = TimeSpan.Zero; waited < _look; waited += _soon)
        {
            await Task.Delay(_soon, clock, ct).ConfigureAwait(false);
            if (starts.SwitchWaits)
            {
                return;
            }
        }
    }

    // The lease first, without a limit: a process that never holds it must not touch the Mate. Then the collector's first pass, which names the Mate's conversation.
    private async Task FirstPass(CancellationToken ct)
    {
        while (held.Current is null)
        {
            await Task.Delay(_second, clock, ct).ConfigureAwait(false);
        }

        for (var waited = 0; waited < FirstPassSeconds && snapshot.Current is null; waited++)
        {
            await Task.Delay(_second, clock, ct).ConfigureAwait(false);
        }
    }

    private async Task Recover(CancellationToken ct)
    {
        for (var attempt = 1; attempt <= RecoverTries; attempt++)
        {
            var scope = scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                try
                {
                    var recovered = await scope.ServiceProvider.GetRequiredService<MateKeeper>().Recover(ct).ConfigureAwait(false);
                    if (!recovered.IsError)
                    {
                        if (recovered.Value is { } status)
                        {
                            LogRecovered(log, status.State, status.Note ?? "its last conversation");
                        }

                        return;
                    }

                    if (!TriesAgain(recovered.Error.Code) || attempt == RecoverTries)
                    {
                        LogFailed(log, recovered.Error.Code, recovered.Error.Message);
                        return;
                    }
                }
                catch (Exception e) when (!ct.IsCancellationRequested)   // boundary: a Mate that can't come back must not stop the control plane
                {
                    LogFailed(log, SindriErrors.ServiceFailed.Code, e.GetType().Name);
                    return;
                }
            }

            await Task.Delay(_retry, clock, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Whether a recovery that ended with <paramref name="code"/> is tried again: the forwarder can't listen yet, or Rex or tmux did not answer.</summary>
    /// <param name="code">The error code.</param>
    /// <returns>True for those two.</returns>
    internal static bool TriesAgain(string code) =>
        string.Equals(code, SindriErrors.MateForwarderDown.Code, StringComparison.Ordinal) || string.Equals(code, SindriErrors.MateStandingUnknown.Code, StringComparison.Ordinal);

    private async Task Look(CancellationToken ct)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            try
            {
                var observed = await scope.ServiceProvider.GetRequiredService<MateKeeper>().Observe(ct).ConfigureAwait(false);
                if (observed.IsError)
                {
                    LogObservationFailed(log, observed.Error.Code, observed.Error.Message);
                }
            }
            catch (Exception e) when (!ct.IsCancellationRequested)   // boundary: one failed look is tried again on the next
            {
                LogObservationFailed(log, SindriErrors.ServiceFailed.Code, e.GetType().Name);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Mate observation failed: {Code} {Detail}")]
    private static partial void LogObservationFailed(ILogger logger, string code, string detail);

    [LoggerMessage(Level = LogLevel.Information, Message = "The Mate is back after the control plane restart: {State}, {Note}")]
    private static partial void LogRecovered(ILogger logger, string state, string note);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Mate did not come back after the control plane restart: {Code} {Detail} (fix: sindri mate restart)")]
    private static partial void LogFailed(ILogger logger, string code, string detail);
}
