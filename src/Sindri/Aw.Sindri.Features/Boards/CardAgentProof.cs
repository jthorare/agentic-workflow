using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>Whether a card's ended agent is really gone, so another session may continue its work or take its place (issue 6774).</summary>
/// <param name="clock">The clock.</param>
/// <param name="snapshot">The last finished scan of the sessions; without one a lost agent is never proven gone.</param>
/// <param name="transcripts">The agents' transcript files; without them a conversation is never known to be missing.</param>
/// <param name="catalog">Where each agent keeps them.</param>
internal sealed class CardAgentProof(TimeProvider clock, ISessionSnapshot? snapshot = null, ITranscripts? transcripts = null, IAgentCatalog? catalog = null)
{
    private static readonly SessionEndReason[] _stopped = [SessionEndReason.Exit, SessionEndReason.Limit, SessionEndReason.Interrupted];

    // why: a pass that could not read tmux, its socket or the processes lists too few sessions, so a missing one is not proven gone (#6261)
    private static readonly string[] _sources = ["tmux", "processes", "unix-sockets", "open-files", "environment"];

    private readonly TimeProvider _clock = clock;

    /// <summary>The time now.</summary>
    internal DateTimeOffset Now => _clock.GetUtcNow();

    /// <summary>
    /// True after an exit, a limit and a stop by Sindri, and after a loss once a later scan no longer has the session. An agent ended as idle
    /// is not: bringing it back is issue 6752.
    /// </summary>
    /// <param name="row">The agent's launch.</param>
    internal bool Over(LaunchRow row) =>
        !row.Live && row.Ended is { } end && (_stopped.Contains(end.Reason) || (end.Reason == SessionEndReason.Lost && NotScanned(row, end.At)));

    /// <summary>
    /// True when the launch's conversation was never written or is deleted, so a resume would find none (an agent closed at Claude Code's trust
    /// question). A sandboxed launch is not judged: where it wrote is its own.
    /// </summary>
    /// <param name="row">The agent's launch.</param>
    internal bool NoConversation(LaunchRow row) =>
        row.Sandbox is null && row.ResumableId is { } session && catalog?.Resolve(row.Target) is { } agent && transcripts?.Missing(agent, session) == true;

    private bool NotScanned(LaunchRow row, DateTimeOffset since) =>
        snapshot?.Current is { } pass && pass.ObservedAt >= since && !pass.Problems.Any(Hides) && !pass.Sessions.Any(s => Is(s, row));

    private static bool Is(ObservedSession session, LaunchRow row) =>
        session.LaunchId == row.Id || session.Ref.Id == row.SessionId || session.Ref.Id == row.ReportedSessionId;

    private static bool Hides(SessionProblem problem) =>
        string.Equals(problem.Code, SindriErrors.SessionsUnavailable.Code, StringComparison.Ordinal) || _sources.Contains(problem.Source, StringComparer.Ordinal)
        // why: a pass that overran published the list before it, or an empty one when there was none
        || (string.Equals(problem.Source, "collector", StringComparison.Ordinal) && string.Equals(problem.Code, SindriErrors.SessionSourceFailed.Code, StringComparison.Ordinal));
}
