namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>One Linear project group of cards on a board, or ungrouped when <paramref name="Key"/> is null (issue 5253).</summary>
internal sealed record BoardProjectGroupView(
    string? Key,
    string? Name,
    IReadOnlyList<string>? Cards,
    IReadOnlyList<string>? PrOnly,
    int OpenCards,
    int DoneCards,
    int MergedPrs,
    int BlockedDecisions,
    int ProofGaps = 0,
    int? OutstandingRequirements = null,
    string? Url = null,
    IReadOnlyList<string>? SessionOnly = null);
