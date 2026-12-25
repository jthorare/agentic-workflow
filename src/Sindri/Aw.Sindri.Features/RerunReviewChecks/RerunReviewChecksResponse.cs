namespace Aw.Sindri.Features.RerunReviewChecks;

/// <summary>How a run-again ended.</summary>
/// <param name="Outcome">rerun; partial or partial-running (GitHub took some); running (the workflow has not ended); nothing (GitHub ran no check again); recent (asked less than a minute ago, not asked now); moved (the PR has another head, nothing ran).</param>
/// <param name="Asked">The failed checks asked to run again.</param>
/// <param name="Accepted">The ones GitHub took.</param>
/// <param name="Reason">GitHub's words for the first it refused.</param>
public sealed record RerunReviewChecksResponse(string Outcome, int Asked = 0, int Accepted = 0, string? Reason = null);
