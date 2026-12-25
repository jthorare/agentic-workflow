namespace Aw.Sindri.Features.RerunReviewChecks;

/// <summary>How a run-again ended.</summary>
/// <param name="Outcome">rerun; moved (the PR has another head, nothing ran); nothing (GitHub ran no check again).</param>
public sealed record RerunReviewChecksResponse(string Outcome);
