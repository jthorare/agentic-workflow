using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Whether a card's ended agent is really gone, so another session may continue its work or take its place (issue 6774).</summary>
/// <param name="clock">The clock.</param>
/// <param name="snapshot">The last finished scan of the sessions; without one a lost agent is never proven gone.</param>
/// <param name="transcripts">The agents' transcript files; without them a conversation is never known to be missing.</param>
/// <param name="catalog">Where each agent keeps them.</param>
/// <param name="files">The turns the launches' hooks reported.</param>
/// <param name="views">The other launches of a conversation.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardAgentProof(
    TimeProvider clock, ISessionSnapshot? snapshot = null, ITranscripts? transcripts = null, IAgentCatalog? catalog = null,
    ILaunchSignals? files = null, IBoardViewReader? views = null)
{
    private static readonly SessionEndReason[] _stopped = [SessionEndReason.Exit, SessionEndReason.Limit, SessionEndReason.Interrupted];

    // why: a pass that could not read tmux, its socket or the processes lists too few sessions, so a missing one is not proven gone (#6261).
    // The collector marks a row whose late read hid no session, and that row doesn't count: lsof is late for minutes on a busy Mac
    private static readonly string[] _sources = ["tmux", "processes", "unix-sockets", "open-files", "environment", "claude-records"];

    private readonly TimeProvider _clock = clock;

    /// <summary>The time now.</summary>
    internal DateTimeOffset Now => _clock.GetUtcNow();

    /// <summary>
    /// True after an exit, a limit and a stop by Sindri, and after a loss once a later scan no longer has the session. An idle end is not: it
    /// stops nothing. See Revivable for whether its conversation may be brought back.
    /// </summary>
    /// <param name="row">The agent's launch.</param>
    internal bool Over(LaunchRow row) =>
        !row.Live && row.Ended is { } end && (_stopped.Contains(end.Reason) || (end.Reason == SessionEndReason.Lost && NotScanned(row, end.At)));

    /// <summary>
    /// Whether the conversation may be brought back: its agent is proven gone, or was ended as idle. An idle end is no proof, so whoever starts a
    /// session then stops the old one first (<see cref="CardOldSession"/>).
    /// </summary>
    internal bool Revivable(LaunchRow row) => Over(row) || row is { Live: false, Ended.Reason: SessionEndReason.Idle };

    /// <summary>Whether the catalog gives <paramref name="row"/>'s agent a resume command (true when no catalog is wired).</summary>
    internal bool CanResume(LaunchRow row) => catalog is null || catalog.Resolve(row.Target)?.Resume is { Count: > 0 };

    /// <summary>Whether a running agent has not reported itself for so long that the card says so.</summary>
    /// <param name="row">The agent's launch.</param>
    internal bool Unheard(LaunchRow row) => row.Live && Now - row.RequestedAt >= LaunchRules.IdleAfter && files?.Started(row.Id) == false;

    /// <summary>True when the agent is gone and left no conversation, so a resume would find none.</summary>
    /// <param name="row">The agent's launch.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    internal async ValueTask<bool> NoConversation(LaunchRow row, CancellationToken cancellationToken)
    {
        if (!Revivable(row) || !Unwritten(row))
        {
            return false;
        }

        if (views is null)
        {
            return true;
        }

        // why: a resume that ended silent wrote nothing of its own, but an earlier launch of the same conversation may have had a turn
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        return listed.IsSuccess && !listed.Value.Any(l => l.SessionId == row.SessionId && files?.HadTurn(l.Id) == true);
    }

    /// <summary>
    /// True when Claude Code is known to have written no conversation for the launch (it may still sit at its trust question). Only a session id
    /// Sindri chose and handed to Claude itself, outside a sandbox, is looked for: for any other, where it wrote is not known. A finished turn
    /// proves the conversation, wherever it was written.
    /// </summary>
    /// <param name="row">The agent's launch.</param>
    internal bool Unwritten(LaunchRow row) =>
        row.Sandbox is null && row.SessionId is { } session && string.Equals(row.Target.Value, "claude-code", StringComparison.Ordinal)
        && RanByArgv(row) && files?.HadTurn(row.Id) != true
        && catalog?.Resolve(row.Target) is { } agent && transcripts?.Missing(agent, session) == true;

    // why: the T3 host runs Claude itself, so the chosen session id never reaches it; the attach command says which host ran this launch
    private static bool RanByArgv(LaunchRow row) =>
        row.Attach is { Count: > 0 } attach && !attach.Any(static a => a.StartsWith("t3code:", StringComparison.Ordinal));

    private bool NotScanned(LaunchRow row, DateTimeOffset since) =>
        snapshot?.Current is { } pass && pass.ObservedAt >= since && Missing(pass, row);

    /// <summary>Whether a pass shows that the launch has no session: it read everything that could show one, and none does.</summary>
    internal static bool Missing(SessionSnapshot pass, LaunchRow row) => !pass.Problems.Any(Hides) && !pass.Sessions.Any(s => Is(s, row));

    /// <summary>Whether a session is the launch's.</summary>
    internal static bool Is(ObservedSession session, LaunchRow row) =>
        session.LaunchId == row.Id || session.Ref.Id == row.SessionId || session.Ref.Id == row.ReportedSessionId;

    /// <summary>Whether a problem of a pass can hide a session: the pass then lists too few, so a session it doesn't list may still be there.</summary>
    /// <param name="problem">The problem.</param>
    internal static bool Hides(SessionProblem problem) => !problem.HidesNoSession && CanHide(problem);

    private static bool CanHide(SessionProblem problem) =>
        string.Equals(problem.Code, SindriErrors.SessionsUnavailable.Code, StringComparison.Ordinal) || _sources.Contains(problem.Source, StringComparer.Ordinal)
        // why: a pass that overran published the list before it, or an empty one when there was none
        || (string.Equals(problem.Source, "collector", StringComparison.Ordinal) && string.Equals(problem.Code, SindriErrors.SessionSourceFailed.Code, StringComparison.Ordinal));
}
