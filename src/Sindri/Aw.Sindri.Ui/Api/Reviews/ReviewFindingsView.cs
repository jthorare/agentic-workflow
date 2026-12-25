namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>The saved review's open findings (review page spec §6.2, "findings").</summary>
/// <param name="ReviewedSha">The head the review looked at; null when unknown.</param>
/// <param name="Items">The findings, the most serious first.</param>
internal sealed record ReviewFindingsView(string? ReviewedSha, IReadOnlyList<ReviewFindingView> Items);
