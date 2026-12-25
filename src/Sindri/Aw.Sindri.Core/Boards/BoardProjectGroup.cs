using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>One Linear project group of cards already on a board, or the ungrouped section when <paramref name="Key"/> is null (issue 5253).</summary>
/// <param name="Key">Stable Linear project key ('linear:project/&lt;id&gt;'), or null for ungrouped cards.</param>
/// <param name="Name">Stored Linear project name; null for ungrouped or when the project record is missing.</param>
/// <param name="Cards">Ids of the stored cards in this group, in board order.</param>
/// <param name="PrOnly">Unlinked open PR references ('owner/name#N') in this group.</param>
/// <param name="OpenCards">Active cards in this group outside Done (stored, PR-only and session-only).</param>
/// <param name="DoneCards">Stored cards in this group inside Done.</param>
/// <param name="MergedPrs">Done stored cards in this group with a linked PR, counted separately from blockers.</param>
/// <param name="BlockedDecisions">Distinct open owner decisions waiting on cards in this group.</param>
/// <param name="ProofGaps">Active cards in this group with failing CI, conflicts, or a failed run.</param>
/// <param name="OutstandingRequirements">Stored open issue count on the Linear project when known; null otherwise.</param>
/// <param name="Url">Stored Linear project link when known; null otherwise.</param>
/// <param name="SessionOnly">Live session-only card keys in this group; null when empty.</param>
public sealed record BoardProjectGroup(
    string? Key,
    string? Name,
    IReadOnlyList<BoardCardId> Cards,
    IReadOnlyList<string> PrOnly,
    int OpenCards,
    int DoneCards,
    int MergedPrs,
    int BlockedDecisions,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int ProofGaps = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? OutstandingRequirements = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Url = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? SessionOnly = null);
