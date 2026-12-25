using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RerunReviewChecks;

/// <summary>Run a PR's failed checks again (POST /sindri/reviews/{owner}/{repo}/{number}/rerun; issue 3099).</summary>
/// <param name="Owner">The PR's repository owner.</param>
/// <param name="Repo">The PR's repository name.</param>
/// <param name="Number">The PR number.</param>
/// <param name="Head">The head sha on the screen: 40 hex digits. A PR that moved on runs nothing.</param>
public sealed record RerunReviewChecksRequest(string Owner, string Repo, int Number, string Head) : ICommand<RerunReviewChecksResponse>;
