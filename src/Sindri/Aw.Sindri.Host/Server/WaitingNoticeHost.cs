using Aw.Kernel.Services;
using Aw.Sindri.Features.WaitingNotice;

namespace Aw.Sindri.Host.Server;

/// <summary>Looks every <see cref="Every"/> for rows that have waited long enough to be told (<see cref="TellWaitingService"/>), so a row is told within that time of becoming due.</summary>
/// <param name="scopes">One scope per look.</param>
/// <param name="clock">Paces the looks.</param>
/// <param name="log">Says why a look failed.</param>
internal sealed partial class WaitingNoticeHost(IServiceScopeFactory scopes, TimeProvider clock, ILogger<WaitingNoticeHost> log) : BackgroundService
{
    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every, clock);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                await Look(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // serve is stopping
        }
    }

    private async Task Look(CancellationToken stoppingToken)
    {
        try
        {
            var scope = scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var told = await scope.ServiceProvider.GetRequiredService<IService<TellWaitingRequest, TellWaitingResponse>>().Handle(new TellWaitingRequest(), stoppingToken).ConfigureAwait(false);
                if (told.IsError)
                {
                    LogFailed(log, told.Error.Code, told.Error.Message);
                }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)   // boundary: a banner must never stop serve
        {
            LogFailed(log, e.GetType().Name, e.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telling what waits failed with {Code}: {Detail}; it looks again in 5 seconds")]
    private static partial void LogFailed(ILogger logger, string code, string detail);
}
