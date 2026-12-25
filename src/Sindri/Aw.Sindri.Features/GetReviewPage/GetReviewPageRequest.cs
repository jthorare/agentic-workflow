using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.GetReviewPage;

/// <summary>The PR review page (GET /sindri/reviews/{owner}/{repo}/{number}; PR review page spec §6.2).</summary>
/// <param name="Owner">The account in the path.</param>
/// <param name="Repo">The repository in the path.</param>
/// <param name="Number">The PR number in the path.</param>
public sealed record GetReviewPageRequest(string Owner, string Repo, int Number) : IQuery<ReviewPageModel>
{
    /// <summary>True to answer with the newest cached page, when there is one, before anything is read from the forge (#6004). The caller reads again without it.</summary>
    public bool Cached { get; init; }
}
