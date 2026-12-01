namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>One decision the engine returned for a question: its wording and the quote behind it (#2974).</summary>
/// <param name="Title">The decision's wording.</param>
/// <param name="Quote">The quote as drawn: the untrusted fence is stripped.</param>
/// <param name="Fenced">The quote as served, fence included; Copy puts this on the clipboard.</param>
internal sealed record AnswerDecision(string Title, string Quote, string Fenced);
