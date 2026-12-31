using Aw.Sindri.Contracts.Home.Http;

namespace Aw.Sindri.Contracts.Reviews.Http;

/// <summary>The one readiness decision for a pull request (issue 5222, PR 2): read-only toward the forge.</summary>
/// <param name="Link">The pull request's link.</param>
/// <param name="Guard">A fenced read's guard (PR 14): the decision records only through the recheck gate. Null keeps PR 2's path.</param>
public sealed record GetReviewReadinessRequest(string Link, RecheckGuard? Guard = null);
