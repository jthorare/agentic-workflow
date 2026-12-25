namespace Aw.Sindri.Core.Sessions;

/// <summary>Focuses a live session's terminal host (collector spec §6.2, CO-4a); never runs tmux directly.</summary>
public interface ISessionFocuser
{
    /// <summary>Brings <paramref name="session"/>'s terminal forward or returns a copy-only outcome.</summary>
    public ValueTask<SessionFocusOutcome> Focus(ObservedSession session, CancellationToken cancellationToken);
}
