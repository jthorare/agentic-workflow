using System.Text.Json.Serialization;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>
/// A card on a board (views.db 0018 'view_board_cards'), keyed by its id, folded from the 'board.card.*' events. A card bound to a PR (<paramref name="PrimaryPr"/>) gets the PR's live
/// review, CI and conflict state read-side (OpenPrBoardComposer); an open PR no card is bound to shows as a PR-only card that is never stored here.
/// </summary>
/// <param name="Id">The card's id.</param>
/// <param name="Board">The board it sits on.</param>
/// <param name="Column">Its column.</param>
/// <param name="Title">Its title.</param>
/// <param name="IssueKey">The tracker issue it stands for (a Linear key), or null.</param>
/// <param name="PrimaryPr">The PR it is bound to, as <see cref="BoardPr"/> writes it ('owner/name#42'), or null.</param>
/// <param name="HandsOff">Whether the owner took the card out of automation.</param>
/// <param name="Version">The card's version: 1 when added, one more on each move, hands-off change, primary PR change and reopen; a title or key edit and a link keep it.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="Source">What the card stands for, the identity its id is derived from (issue 5247); null for a card recorded before sources.</param>
/// <param name="Conflicts">The links the card asked for and another card holds (SND-CARD-001), oldest first; null or empty when there are none.</param>
/// <param name="Reopened">Why the card was last reopened, or null when it never was.</param>
public sealed record BoardCardRow(
    BoardCardId Id, BoardId Board, string Column, string Title, string? IssueKey, string? PrimaryPr, bool HandsOff, long Version, DateTimeOffset UpdatedAt,
    BoardCardSource? Source = null, IReadOnlyList<BoardCardConflict>? Conflicts = null, BoardCardReopen? Reopened = null)
{
    /// <summary>Whether the card was archived (settled after its PR merged); filtered out of active board views while kept for revert-reopen.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Archived { get; init; }

    /// <summary>Whether the owner took the card off the board by hand: automation and Linear sync leave it alone until it is restored. Implies <see cref="Archived"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Removed { get; init; }

    /// <summary>Why Auto-move left the card where it is (issue 5567); gone with the card's next move, hands-off change or reopen.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardCardAutoMove? AutoMove { get; init; }

    /// <summary>The agent a person chose for the card's new conversations (issue 6916), or null for Claude Code.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Agent { get; init; }

    /// <summary>The person's notes on the card, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Notes { get; init; }

    /// <summary>The priority word, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Priority { get; init; }

    /// <summary>The due date as typed, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Due { get; init; }

    /// <summary>The labels as typed, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Labels { get; init; }

    /// <summary>Gets where the card stands in its column's skills, as of the last stay a skill was sent for.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ColumnSequence? ColumnRun { get; init; }

    /// <summary>What the owner asks of this card's proof; null lets the board decide.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardProofPolicy? ProofPolicy { get; init; }

    /// <summary>One comparison and counts. The file store holds the full proof.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardCardProofSummary? ProofSummary { get; init; }
}
