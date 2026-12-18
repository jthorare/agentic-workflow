using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What a 'board_card_upsert' node asks <see cref="IBoardWritePort"/> to upsert.</summary>
/// <param name="Run">The workflow run upserting the card.</param>
/// <param name="Board">The target board id.</param>
/// <param name="Title">The card title, 1 to 300 characters on one line.</param>
/// <param name="Column">Initial column for a new card, or null for the board's first column.</param>
/// <param name="LinearIssue">Linear issue immutable UUID or 'linear:issue/&lt;uuid&gt;', or null for local work.</param>
/// <param name="IssueKey">Display issue key ('AW-12'), or null.</param>
/// <param name="Workspace">Linear workspace slug for display, or null.</param>
/// <param name="LocalKey">Stable key for local work without a Linear issue, or null.</param>
public sealed record BoardCardToUpsert(
    WorkflowRunId Run,
    BoardId Board,
    string Title,
    string? Column = null,
    string? LinearIssue = null,
    string? IssueKey = null,
    string? Workspace = null,
    string? LocalKey = null);
