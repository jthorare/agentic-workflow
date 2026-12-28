using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.StopSession;

/// <summary>Finds the one agent a person wants to stop, and refuses those a stop of the launch would not end alone.</summary>
/// <param name="snapshot">The collector's list.</param>
/// <param name="launches">The launches.</param>
/// <param name="processes">Whether the listed agent still runs: the list is some seconds old.</param>
internal sealed class StoppableSessions(ISessionSnapshot snapshot, ILaunchViews launches, IAgentProcesses processes)
{
    /// <summary>The agent and its launch; null when it has ended already.</summary>
    /// <param name="reference">The session's name: the agent's own id, or its terminal's.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    internal async ValueTask<Result<StoppableSession?>> Find(SessionRef reference, CancellationToken cancellationToken)
    {
        var pass = snapshot.Current;
        if (pass is not null && SessionRows.Unavailable(pass.Problems) is { } unavailable)
        {
            return unavailable;
        }

        if (pass?.Sessions.FirstOrDefault(s => Is(s, reference)) is not { } session)
        {
            return pass?.RecentlyEnded.Any(e => Is(e.Session, reference)) == true
                ? Results.Success<StoppableSession?>(value: null)
                : SindriErrors.SessionNotFound.With("no agent with that name runs");
        }

        return await Check(pass, session, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<StoppableSession?>> Check(SessionSnapshot pass, ObservedSession session, CancellationToken cancellationToken)
    {
        if (session.LaunchId is not { } launch)
        {
            return SindriErrors.SessionNotStopped.With("Sindri didn't start this agent (fix: end it in its own terminal)");
        }

        if (!processes.Runs(session.Pid, session.StartTicks, cancellationToken))
        {
            return Results.Success<StoppableSession?>(value: null);
        }

        var row = await launches.Get(launch, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        return row.Value is { } known && Shares(pass, session, known)
            ? SindriErrors.SessionNotStopped.With("Another agent runs in the same terminal, and a stop would end both (fix: end this one in the terminal)")
            : new StoppableSession(session, launch);
    }

    private static bool Is(ObservedSession session, SessionRef reference) =>
        session.Ref.Equals(reference)
        || (session.LaunchId is { } launch && session.Ref.Provider == reference.Provider && string.Equals(LaunchSessionName.For(launch), reference.Id.Value, StringComparison.Ordinal));

    // why: an agent that another agent started inherits its launch, and a stop of the launch would end the outer one
    private static bool Shares(SessionSnapshot pass, ObservedSession session, LaunchRow row) =>
        session.Ref.Id != row.SessionId && session.Ref.Id != row.ReportedSessionId && pass.Sessions.Any(s => s.LaunchId == row.Id && !s.Ref.Equals(session.Ref));
}
