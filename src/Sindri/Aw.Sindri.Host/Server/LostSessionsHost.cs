using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Host.Server;

/// <summary>
/// Ends the launched sessions that went silent (API spec §8.1): every 10 s, a session with no heartbeat for 120 s gets 'session.ended' with reason lost, so a closed
/// tab or a killed wrap clears the double-launch guard. At start it also removes the capture rules and id files a dead launch left (older than 60 s; by then
/// 'session wrap' has read them, so a running session loses nothing).
/// </summary>
internal sealed partial class LostSessionsHost(IServiceScopeFactory scopes, TimeProvider clock, ILogger<LostSessionsHost> log) : BackgroundService
{
    private static readonly TimeSpan _every = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _stale = TimeSpan.FromSeconds(60);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var filesSwept = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(_every, clock, stoppingToken).ConfigureAwait(false);
                var scope = scopes.CreateAsyncScope();
                await using (scope.ConfigureAwait(false))
                {
                    await scope.ServiceProvider.GetRequiredService<LaunchRevival>().SweepSilent(scope.ServiceProvider.GetRequiredService<IViewReader>(), stoppingToken).ConfigureAwait(false);
                    var lost = scope.ServiceProvider.GetRequiredService<ILostSessions>();
                    filesSwept = filesSwept || await lost.SweepFiles(_stale, stoppingToken).ConfigureAwait(false) is not null;   // once, as soon as the views know which sessions are live
                    var ended = await lost.Sweep(stoppingToken).ConfigureAwait(false);
                    if (ended > 0)
                    {
                        LogLost(log, ended);
                    }

                    await SweepTurns(scope.ServiceProvider, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)   // boundary: a broken sweep must not stop the process; the next one tries again
            {
                LogFailed(log, e.GetType().Name, e.Message);
            }
        }
    }

    // The sessions whose turn ended: the idle ones are ended, and a long wait for background work is said on Needs you (issue 6245).
    private async Task SweepTurns(IServiceProvider services, CancellationToken cancellationToken)
    {
        // why: first, so a card whose agent stayed idle is told before the next sweep ends that agent's session
        var told = await services.GetRequiredService<IIdleCardAgents>().Sweep(cancellationToken).ConfigureAwait(false);
        if (told > 0)
        {
            LogSilent(log, told);
        }

        var idle = await services.GetRequiredService<IIdleSessions>().Sweep(cancellationToken).ConfigureAwait(false);
        if (idle > 0)
        {
            LogIdle(log, idle);
        }

        _ = await services.GetRequiredService<IWaitingSteps>().Sweep(cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} launched session(s) went silent for 120 s and were ended as lost")]
    private static partial void LogLost(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} launched session(s) ended a turn without reporting and were ended as idle")]
    private static partial void LogIdle(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "{Count} card agent(s) stayed idle without an outcome for their column's skill, and their cards wait for a person")]
    private static partial void LogSilent(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The silent-session sweep threw {Type}: {Detail}; trying again")]
    private static partial void LogFailed(ILogger logger, string type, string detail);
}
