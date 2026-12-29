using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RerunReviewChecks;

/// <summary>A person runs the failed checks of a pull request's head again (POST /sindri/reviews/{owner}/{repo}/{number}/rerun-checks).</summary>
/// <param name="Owner">The PR's repository owner.</param>
/// <param name="Repo">The PR's repository name.</param>
/// <param name="Number">The PR number.</param>
/// <param name="Head">The commit whose failed checks run again.</param>
internal sealed record RerunReviewChecksRequest(string Owner, string Repo, int Number, string Head) : ICommand<RerunReviewChecksResponse>;
