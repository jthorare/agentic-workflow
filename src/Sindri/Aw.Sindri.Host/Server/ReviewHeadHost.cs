using Aw.Sindri.Features.ListReviews;

namespace Aw.Sindri.Host.Server;

/// <summary>Reads the CI of the PRs the Reviews list asked about from the forge, one ask at a time, stores it and tells the app when something changed (#5996): GET /sindri/reviews only reads what this loop stored.</summary>
/// <param name="asked">The PRs the list asked about.</param>
/// <param name="reader">Reads them from the forge and stores their summaries.</param>
/// <param name="signal">Tells the app when what is stored changed.</param>
/// <param name="log">Warns when a pass threw.</param>
internal sealed partial class ReviewHeadHost(ReviewHeadReads asked, ReviewSummaryReader reader, ReviewCiSignal signal, ILogger<ReviewHeadHost> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var ask = await asked.Next(stoppingToken).ConfigureAwait(false);
                await Pass(ask, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)   // boundary: a pass that throws must not stop the loop; the rows keep their stored CI and the next list asks again
            {
                LogFailed(log, e.GetType().Name, e.Message);
            }
        }
    }

    private async Task Pass(ReviewHeadAsk ask, CancellationToken stoppingToken)
    {
        var changed = 0;
        try
        {
            _ = await reader.Read(ask.Pulls, ask.Review, () => Interlocked.Increment(ref changed), stoppingToken).ConfigureAwait(false);
        }
        finally
        {
            asked.Answered(ask.Pulls);   // also after a failed read: a red head waits its few minutes, a running or unread one is asked about by the next list anyway
            await signal.Changed(Volatile.Read(ref changed), stoppingToken).ConfigureAwait(false);   // also after a pass that threw halfway: what it stored is there
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the Reviews list's CI threw {Type}: {Detail}; the next list asks again")]
    private static partial void LogFailed(ILogger logger, string type, string detail);
}
