namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>The answer of POST /sindri/reviews/{owner}/{repo}/{number}/review.</summary>
/// <param name="Outcome">sent, already-sent, moved or line-refused.</param>
internal sealed record ReviewSent(string Outcome);
