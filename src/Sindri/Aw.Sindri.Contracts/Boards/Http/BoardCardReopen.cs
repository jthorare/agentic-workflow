namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Why a card was last reopened (issue 5247): the same card comes back, with the reason on it.</summary>
/// <param name="Reason">The reason, one line.</param>
/// <param name="RevertPr">The PR that reverted the card's fix ('owner/name#42'), or null when the reopen had another cause.</param>
/// <param name="At">When.</param>
public sealed record BoardCardReopen(string Reason, string? RevertPr, DateTimeOffset At);
