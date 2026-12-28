using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Chat;

namespace Aw.Sindri.Features.SessionChat;

/// <summary>Finds the session a chat names, and tells whether it has a chat and can be typed into.</summary>
/// <param name="snapshot">The observed sessions.</param>
/// <param name="typing">Tells whether a process runs in a session's pane right now.</param>
/// <param name="processes">Tells which files a process has open.</param>
internal sealed class SessionSeats(ISessionSnapshot snapshot, ISessionTyping typing, IProcessTable processes)
{
    private const string Own = "sindri";

    /// <summary>A live session, or one that ended in the last minutes. No other transcript is ever opened.</summary>
    /// <param name="reference">The session.</param>
    /// <returns>It, SND-SESSION-002 where sessions can't be seen, or SND-SESSION-404.</returns>
    internal Result<SessionSeat> Find(SessionRef reference)
    {
        var pass = snapshot.Current;
        if (pass is not null && SessionRows.Unavailable(pass.Problems) is { } unavailable)
        {
            return unavailable;
        }

        if (pass is not null && SessionRows.Find(pass, reference) is { } live)
        {
            return new SessionSeat(live, Ended: false);
        }

        var ended = pass?.RecentlyEnded.LastOrDefault(e => e.Session.Ref.Equals(reference));
        return ended is null ? SindriErrors.SessionNotFound.With("no live session has that ref") : new SessionSeat(ended.Session, Ended: true);
    }

    internal bool HasChat(SessionSeat seat) => ChatAgents.HasChat(seat.Session, processes);

    /// <summary>Whether a message can be typed into the session now.</summary>
    /// <param name="seat">The session, which has a chat.</param>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <returns>True for a live session on Sindri's own tmux server whose process is in the pane. Never for the Mate, which has its own chat.</returns>
    internal async ValueTask<bool> CanType(SessionSeat seat, CancellationToken cancellationToken) =>
        !seat.Ended && OwnSession(seat.Session) is { } name && !string.Equals(name, MateSession.Name, StringComparison.Ordinal) && !HasOlder(seat.Session, name)
        && await typing.IsThere(name, seat.Session.Pid, seat.Session.StartTicks, cancellationToken).ConfigureAwait(false);

    /// <summary>The session's tmux session name on Sindri's own server, or null.</summary>
    /// <param name="session">The session.</param>
    /// <returns>The name.</returns>
    internal static string? OwnSession(ObservedSession session) =>
        session.Host.Tmux is { Session: { } name } tmux && string.Equals(tmux.SocketKind, Own, StringComparison.Ordinal) ? name : null;

    // why: an agent that another one started runs in the same terminal, so what is typed there goes to the oldest one (issue 5668)
    private bool HasOlder(ObservedSession session, string name) =>
        (snapshot.Current?.Sessions ?? []).Any(other => other.StartTicks < session.StartTicks && string.Equals(OwnSession(other), name, StringComparison.Ordinal));
}
