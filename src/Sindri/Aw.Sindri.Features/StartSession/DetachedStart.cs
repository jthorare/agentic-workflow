using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.StartSession;

/// <summary>
/// Makes a start (<see cref="StartLaunch"/>) apart from the caller's connection (issue 7039): a phone that leaves the app cuts it, and that must not leave a half-made start. It ends at <see cref="Limit"/> or when
/// Sindri stops. Either one while tmux starts ends the session, but can leave its new worktree; a process that is killed can leave both.
/// </summary>
/// <param name="launch">Makes the worktree and the session.</param>
/// <param name="book">The stored starts: a replay after a restart keeps its session.</param>
/// <param name="host">Ends the session of a start that was cut short.</param>
/// <param name="gate">Says when Sindri stops.</param>
/// <param name="clock">The clock of the limit.</param>
internal sealed class DetachedStart(StartLaunch launch, IStartedSessions book, ISessionHost host, ICommandGate gate, TimeProvider clock)
{
    // why: longer than a worktree make may take by itself (30 min), so it only ends a start that hangs
    internal static readonly TimeSpan Limit = TimeSpan.FromMinutes(35);

    /// <summary>The started session, or why there is none. An error of kind Conflict says that the act id started earlier.</summary>
    internal async ValueTask<Result<StartedEntry>> Run(StartSessionRequest request, StartPlan plan, string actId)
    {
        using var limit = new CancellationTokenSource(Limit, clock);
        using var running = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, gate.Stopping);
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
        if (await book.Find(ActId.From(actId), CancellationToken.None).ConfigureAwait(false) is not null)
        {
            return KernelErrors.Conflict.With($"{actId} started earlier");
        }

        _ = await host.Stop(new HostRef(host.Kind, "sindri-" + actId), CancellationToken.None).ConfigureAwait(false);
        return SindriErrors.AgentStartFailed.With(gate.Stopping.IsCancellationRequested
            ? "Sindri is stopping, so the session was not started; start it again after the next start"
            : string.Create(CultureInfo.InvariantCulture, $"the session was not started within {Limit.TotalMinutes} min"));
    }
}
