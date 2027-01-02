using Aw.Kernel;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.StopProcess;

/// <summary>What a running serve has at work, which a stop ends: the Temporal worker and its dev server, and the launched sessions that <see cref="SessionsToEnd"/> names.</summary>
internal sealed partial class ServeWork(TemporalRuntime temporal, SessionsToEnd ending, ILaunchShutdown? launches = null, ILogger<ServeWork>? log = null)
{
    /// <summary>Stops the worker, then the dev server.</summary>
    /// <param name="cancellationToken">Cancels the stop.</param>
    /// <returns>Success, or the error that kept the server running.</returns>
    public ValueTask<Result<Unit>> StopTemporal(CancellationToken cancellationToken) => temporal.Stop(cancellationToken);

    /// <summary>
    /// Ends the launched sessions that this stop ends (issue 6025: by default only the sandboxed ones; every other goes on under its wrap), never throwing. Call it while the lease is
    /// held, or no end can be recorded and the sessions read as live until the silence sweep calls them lost. The worker stops first, so no workflow takes the next node on an end it sees here; the next serve reads the ends.
    /// </summary>
    /// <param name="agents">True ends every session (<c lang="bash">sindri stop --agents</c>).</param>
    /// <returns>The launches that nobody saw end after a stop of all of them (still there, or the host could not be asked), and whether the 20 seconds ran out or the stop threw before that was known.</returns>
    public async ValueTask<(IReadOnlyList<(LaunchId Launch, bool Running)> Left, bool Unconfirmed)> EndSessions(bool agents)
    {
        if (launches is null)
        {
            return ([], false);
        }

        temporal.StopWorker();
        await temporal.WaitForWorker(CancellationToken.None).ConfigureAwait(false);
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            return (await ending.End(agents, launches, bound.Token).ConfigureAwait(false), false);
        }
        catch (OperationCanceledException)
        {
            return ([], true);   // overran: the rest stay live and the next serve's sweep ends the dead ones as lost
        }
        catch (Exception e) when (e is not OperationCanceledException)   // boundary: the worker is stopped already, so the stop has to go on and release the lease whatever this threw
        {
            if (log is not null)
            {
                EndFailed(log, e.GetType().Name, e.Message);
            }

            return ([], true);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ending the launched sessions threw {Type}: {Detail}; the stop goes on and the next serve's sweep ends the dead ones as lost")]
    private static partial void EndFailed(ILogger logger, string type, string detail);
}
