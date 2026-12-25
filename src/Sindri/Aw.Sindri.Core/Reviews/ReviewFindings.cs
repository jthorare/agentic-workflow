namespace Aw.Sindri.Core.Reviews;

/// <summary>The open findings of the review an agent saved for a pull request.</summary>
/// <param name="ReviewedSha">The head the review looked at, or null when the file names none.</param>
/// <param name="Items">The findings not yet addressed, the most serious first.</param>
public sealed record ReviewFindings(string? ReviewedSha, IReadOnlyList<ReviewFinding> Items);
