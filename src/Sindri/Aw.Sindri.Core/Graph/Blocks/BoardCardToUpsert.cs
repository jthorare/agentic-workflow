using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What a 'board_card_upsert' node asks <see cref="IBoardWritePort"/> to upsert.</summary>
/// <param name="Board">The target board id.</param>
/// <param name="Title">The card title, 1 to 300 characters on one line.</param>
/// <param name="Column">Initial column for a new card, or null for the board's first column.</param>
/// <param name="LinearIssue">Linear issue immutable UUID or 'linear:issue/&lt;uuid&gt;', or null for local work.</param>
/// <param name="IssueKey">Display issue key ('AW-12'), or null.</param>
/// <param name="Workspace">Linear workspace slug for display, or null.</param>
/// <param name="LocalKey">Stable key for local work without a Linear issue, or null.</param>
/// <param name="Notes">Text that replaces the card's notes, or null to leave them as they are.</param>
/// <param name="Evidence">The file or link the card stands for, or null. A card of other work that holds it already is the answer, unchanged, and no card is added. It needs a Linear issue or a local key.</param>
public sealed record BoardCardToUpsert(
    BoardId Board,
    string Title,
    string? Column = null,
    string? LinearIssue = null,
    string? IssueKey = null,
    string? Workspace = null,
    string? LocalKey = null,
    string? Notes = null,
    string? Evidence = null);
