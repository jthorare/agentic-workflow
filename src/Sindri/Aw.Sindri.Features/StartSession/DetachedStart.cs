using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.StartSession;

/// <summary>
/// Makes a start (<see cref="StartLaunch"/>) apart from the caller's connection (issue 7039): a phone that leaves the app cuts it, and that must not leave a half-made start. It ends at <see cref="Limit"/> or when
/// Sindri stops. Either one while tmux starts ends the session, but can leave its new worktree; a process that is killed can leave both.
/// </summary>
/// <param name="launch">Makes the worktree and the session.</param>
/// <param name="host">Ends the session of a start that was cut short.</param>
/// <param name="shutdown">Says when Sindri stops, on every path: a stop request, a lost lease, a failed stop.</param>
/// <param name="clock">The clock of the limit.</param>
internal sealed class DetachedStart(StartLaunch launch, ISessionHost host, IShutdown shutdown, TimeProvider clock)
{
    // why: longer than any worktree make (60 s here; 30 min with pull request 6313), so it only ends a start that hangs
    internal static readonly TimeSpan Limit = TimeSpan.FromMinutes(35);

    /// <summary>The started session, or why there is none. The caller has checked that <paramref name="actId"/> has no stored start.</summary>
    internal async ValueTask<Result<StartedEntry>> Run(StartSessionRequest request, StartPlan plan, string actId)
    {
        using var limit = new CancellationTokenSource(Limit, clock);
        using var running = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, shutdown.Stopping);
        try
        {
            return await launch.Run(request, plan, actId, running.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (running.IsCancellationRequested)
        {
            return await CutShort(actId).ConfigureAwait(false);
        }
    }

    private async ValueTask<Error> CutShort(string actId)
    {
        _ = await host.Stop(new HostRef(host.Kind, "sindri-" + actId), CancellationToken.None).ConfigureAwait(false);
        return SindriErrors.AgentStartFailed.With(shutdown.Stopping.IsCancellationRequested
            ? "Sindri is stopping, so the session was not started; start it again after the next start"
            : string.Create(CultureInfo.InvariantCulture, $"the session was not started within {Limit.TotalMinutes} min"));
    }
}
