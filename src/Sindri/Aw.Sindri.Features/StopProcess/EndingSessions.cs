using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Launch;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.StopProcess;

/// <summary>Ends the launched sessions of a process that is stopping.</summary>
/// <param name="launches">The sessions; null ends none.</param>
/// <param name="log">The log, under the stop's own category.</param>
internal sealed partial class EndingSessions(ILaunchShutdown? launches = null, ILogger<StopProcessService>? log = null)
{
    // While the lease is held, or no end can be recorded and the sessions read as live until the silence sweep calls them lost. The worker stops first, so no
    // workflow takes the next node on an end it sees here; the next serve reads the ends.
    /// <summary>Stops the worker, then ends every session, waiting 20 seconds at most.</summary>
    /// <param name="temporal">The worker to stop.</param>
    /// <returns>A task that ends when the sessions did, or the time ran out.</returns>
    internal async ValueTask End(TemporalRuntime temporal)
    {
        if (launches is null)
        {
            return;
        }

        temporal.StopWorker();
        await temporal.WaitForWorker(CancellationToken.None).ConfigureAwait(false);
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            _ = await launches.StopAll(bound.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // overran: the rest stay live and the next serve's sweep ends the dead ones as lost
        }
        catch (Exception e) when (e is not OperationCanceledException)   // boundary: the worker is stopped already, so the stop has to go on and release the lease whatever this threw
        {
            if (log is not null)
            {
                EndFailed(log, e.GetType().Name, e.Message);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ending the launched sessions threw {Type}: {Detail}; the stop goes on and the next serve's sweep ends the dead ones as lost")]
    private static partial void EndFailed(ILogger logger, string type, string detail);
}
