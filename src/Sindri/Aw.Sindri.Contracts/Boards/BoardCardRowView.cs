namespace Aw.Sindri.Contracts.Boards;

/// <summary>A stored card.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Column">Its column.</param>
/// <param name="Title">Its title, as served (the app strips control and direction characters before it draws it).</param>
/// <param name="IssueKey">The tracker issue it stands for, or null.</param>
/// <param name="PrimaryPr">The PR it is bound to ('owner/name#42'), or null.</param>
/// <param name="HandsOff">Whether the owner took the card out of automation.</param>
/// <param name="Version">The card's optimistic concurrency version.</param>
/// <param name="AutoMove">Why Auto-move left the card where it is, or null.</param>
/// <param name="Notes">The saved notes, or null.</param>
/// <param name="Priority">The saved priority, or null.</param>
/// <param name="Due">The saved due date, or null.</param>
/// <param name="Labels">The saved labels, or null.</param>
/// <param name="UpdatedAt">When it last changed, or null.</param>
public sealed record BoardCardRowView(
    string Id,
    string Column,
    string Title,
    string? IssueKey = null,
    string? PrimaryPr = null,
    bool HandsOff = false,
    long Version = 0,
    BoardCardAutoMoveView? AutoMove = null,
    string? Notes = null, string? Priority = null, string? Due = null, string? Labels = null, DateTimeOffset? UpdatedAt = null)
{
    /// <inheritdoc />
    public override string ToString() => "BoardCardRowView(hidden)";
}
