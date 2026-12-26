using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Host.Server;

/// <summary>
/// The pass over ended runs behind the re-run an answer asks for (issue 6370), while this process holds the lease: at serve start, so a restart between a run's end and the start loses
/// nothing, then once a minute for a start that failed for now. The finish step starts the rest at once.
/// </summary>
internal sealed partial class AnswerRerunHost(IAnswerReruns reruns, HeldLease held, TimeProvider clock, ILogger<AnswerRerunHost> log) : BackgroundService
{
    private static readonly TimeSpan _noLease = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _every = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var leased = held.Current is not null;
                if (leased)
                {
                    await Pass(stoppingToken).ConfigureAwait(false);
                }

                await Task.Delay(leased ? _every : _noLease, clock, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    private async Task Pass(CancellationToken stoppingToken)
    {
        try
        {
            var started = await reruns.StartEnded(stoppingToken).ConfigureAwait(false);
            if (started.IsError)
            {
                LogFailed(log, started.Error.Code, started.Error.Message);
            }
            else if (started.Value > 0)
            {
                LogStarted(log, started.Value);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)   // boundary: a broken pass must not stop the process; the next one tries again
        {
            LogFailed(log, e.GetType().Name, e.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Started {Count} re-run(s) an answer asked for")]
    private static partial void LogStarted(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not start every re-run an answer asked for ({Code}: {Detail}); trying again in a minute")]
    private static partial void LogFailed(ILogger logger, string code, string detail);
}
