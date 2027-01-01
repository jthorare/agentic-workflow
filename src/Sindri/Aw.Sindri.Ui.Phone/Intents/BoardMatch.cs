namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>Result of matching a spoken board name against known boards.</summary>
/// <param name="Kind">Whether the query matched one board, multiple boards, or none.</param>
/// <param name="Board">The matched board when <see cref="Kind"/> is <see cref="BoardMatchKind.Matched"/>.</param>
/// <param name="Candidates">The candidate boards when <see cref="Kind"/> is <see cref="BoardMatchKind.Ambiguous"/>.</param>
internal sealed record BoardMatch(
    BoardMatchKind Kind,
    BoardSummary? Board = null,
    IReadOnlyList<BoardSummary>? Candidates = null);
