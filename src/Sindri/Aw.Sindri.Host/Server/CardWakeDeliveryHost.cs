using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Host.Server;

/// <summary>The delivery of waiting card messages (issue 6030), every two seconds while this process holds the lease.</summary>
internal sealed partial class CardWakeDeliveryHost(IServiceScopeFactory scopes, HeldLease held, TimeProvider clock, ILogger<CardWakeDeliveryHost> log) : BackgroundService
{
    private static readonly TimeSpan _every = TimeSpan.FromSeconds(2);

    private bool _started;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (held.Current is not null)
                {
                    await Pass(stoppingToken).ConfigureAwait(false);
                }

                await Task.Delay(_every, clock, stoppingToken).ConfigureAwait(false);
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
            await using var scope = scopes.CreateAsyncScope();
            var delivery = scope.ServiceProvider.GetRequiredService<ICardWakeDelivery>();
            var done = _started ? await delivery.Pass(stoppingToken).ConfigureAwait(false) : await delivery.Start(stoppingToken).ConfigureAwait(false);
            if (done.IsError)
            {
                LogFailed(log, done.Error.Code, done.Error.Message);
                return;
            }

            _started = true;
        }
        catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)   // boundary: a broken pass must not stop the process; the next one tries again
        {
            LogFailed(log, e.GetType().Name, e.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Card messages could not be delivered ({Code}: {Detail}); trying again")]
    private static partial void LogFailed(ILogger logger, string code, string detail);
}
