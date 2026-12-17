using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A session was linked to what it works on; a later link replaces it.</summary>
/// <param name="Session">The session's id.</param>
/// <param name="ProjectId">The project, or null.</param>
/// <param name="IssueKey">The tracker issue, or null.</param>
/// <param name="PrimaryPr">The PR ('owner/name#42'), or null.</param>
/// <param name="Card">The board card, or null.</param>
public sealed record SessionLinked(SessionId Session, ProjectId? ProjectId, string? IssueKey, string? PrimaryPr, BoardCardId? Card);
