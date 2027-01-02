using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Host.Server;

/// <summary>
/// The pass over ended runs behind Auto-move (issue 5567), while this process holds the lease: at serve start it settles the runs that ended while nothing was there to
/// move their card, then once a minute the ones whose finish step could not (the views were behind, Temporal was not there). The finish step settles the rest at once.
/// </summary>
internal sealed partial class BoardRunOutcomesHost(IBoardRunOutcomes outcomes, HeldLease held, TimeProvider clock, ILogger<BoardRunOutcomesHost> log) : BackgroundService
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
            var settled = await outcomes.SettleEnded(stoppingToken).ConfigureAwait(false);
            if (settled.IsError)
            {
                LogFailed(log, settled.Error.Code, settled.Error.Message);
            }
            else if (settled.Value > 0)
            {
                LogMoved(log, settled.Value);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)   // boundary: a broken pass must not stop the process; the next one tries again
        {
            LogFailed(log, e.GetType().Name, e.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Auto-move moved {Count} card(s) whose run ended before")]
    private static partial void LogMoved(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Auto-move could not settle every ended run ({Code}: {Detail}); trying again in a minute")]
    private static partial void LogFailed(ILogger logger, string code, string detail);
}
