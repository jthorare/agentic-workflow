using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>One Linear project group of cards already on a board, or ungrouped when <paramref name="Key"/> is null (issue 5253).</summary>
public sealed record BoardProjectGroup(
    string? Key, string? Name, IReadOnlyList<BoardCardId> Cards, IReadOnlyList<string> PrOnly,
    int OpenCards, int DoneCards, int MergedPrs, int BlockedDecisions,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int ProofGaps = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? OutstandingRequirements = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Url = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? SessionOnly = null);
