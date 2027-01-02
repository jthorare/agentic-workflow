using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>What an agent session works on (views.db 0018 'view_session_links'), keyed by the session id, folded from 'session.linked' and 'session.unlinked'.</summary>
/// <param name="Session">The session's id.</param>
/// <param name="ProjectId">The project it works for, or null.</param>
/// <param name="IssueKey">The tracker issue, or null.</param>
/// <param name="PrimaryPr">The PR it works on ('owner/name#42'), or null.</param>
/// <param name="Card">The board card, or null.</param>
/// <param name="At">When it was linked.</param>
public sealed record SessionLinkRow(SessionId Session, ProjectId? ProjectId, string? IssueKey, string? PrimaryPr, BoardCardId? Card, DateTimeOffset At)
{
    /// <inheritdoc />
    public override string ToString() => "SessionLinkRow(hidden)";
}
