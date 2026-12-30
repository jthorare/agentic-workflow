using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Host.Server;

/// <summary>Before serve takes requests it ends what the runs of a crashed Sindri left behind; when serve stops it ends the open runs. The lease is held by then, so no other Sindri's runs are touched.</summary>
/// <param name="runner">Has the runs.</param>
/// <param name="log">The log.</param>
internal sealed partial class WorkshopHost(IWorkshopRunner runner, ILogger<WorkshopHost> log) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var left = await runner.Recover(cancellationToken).ConfigureAwait(false);
            if (left > 0)
            {
                LogLeft(log, left);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)   // boundary: Sindri starts without it, and the records stay for the next start
        {
            LogFailed(log, e.GetType().Name, e.Message);
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken) => await runner.StopAll(cancellationToken).ConfigureAwait(false);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} workshop run(s) of the previous Sindri still have processes that didn't end; the next start tries again")]
    private static partial void LogLeft(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ending the workshop runs of the previous Sindri threw {Type}: {Detail}; the next start tries again")]
    private static partial void LogFailed(ILogger logger, string type, string detail);
}
