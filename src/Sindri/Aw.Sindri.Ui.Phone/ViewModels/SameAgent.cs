using System.Globalization;
using Aw.Sindri.Ui.Api.Sessions;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// What shows that a row with an agent's own id is the agent that had a stand-in id: the same process in the same tmux pane of a start of Sindri. The stand-in id also
/// holds the time the process started, but a row with the agent's own id doesn't say it, so nothing is followed outside such a start.
/// </summary>
/// <param name="Pid">The agent's process.</param>
/// <param name="Session">Its tmux session.</param>
/// <param name="Pane">Its pane there, or null.</param>
/// <param name="LaunchId">Its launch, or null.</param>
internal sealed record SameAgent(int Pid, string Session, string? Pane, string? LaunchId)
{
    /// <summary>The proof a row with a stand-in id gives.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The proof, or null for a row that gives none.</returns>
    internal static SameAgent? Of(SessionRowView row) =>
        // why: a start of Sindri has its own tmux session and no shell behind the agent, so no later process there can get its number
        row is { IdKnown: false, Pid: { } pid, Host.Session: { } session }
            && row.Id.StartsWith(string.Create(CultureInfo.InvariantCulture, $"pid-{pid}-"), StringComparison.Ordinal)
            && (row.LaunchId is not null || session.StartsWith("sindri-", StringComparison.Ordinal))
            ? new SameAgent(pid, session, row.Host.Pane, row.LaunchId)
            : null;

    /// <summary>Whether a row is this agent under its own id.</summary>
    /// <param name="row">The row.</param>
    /// <returns>True only when every field agrees.</returns>
    internal bool Matches(SessionRowView row) =>
        row.IdKnown && row.Pid == Pid
        && string.Equals(row.Host.Session, Session, StringComparison.Ordinal)
        && string.Equals(row.Host.Pane, Pane, StringComparison.Ordinal)
        && string.Equals(row.LaunchId, LaunchId, StringComparison.Ordinal);
}
