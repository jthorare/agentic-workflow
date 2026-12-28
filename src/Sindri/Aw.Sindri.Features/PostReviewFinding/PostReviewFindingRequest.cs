using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.PostReviewFinding;

/// <summary>A person posts one finding of a review as a comment on its line (POST /sindri/reviews/{owner}/{repo}/{number}/comment).</summary>
/// <param name="Owner">The PR's repository owner.</param>
/// <param name="Repo">The PR's repository name.</param>
/// <param name="Number">The PR number.</param>
/// <param name="Head">The commit the finding was made for.</param>
/// <param name="Path">The file.</param>
/// <param name="Line">The line in the new file.</param>
/// <param name="Text">The comment to post, as the person left it.</param>
/// <param name="Finding">The finding's own words, which tell one finding from another: an edited comment is still the same finding.</param>
internal sealed record PostReviewFindingRequest(string Owner, string Repo, int Number, string Head, string Path, int Line, string Text, string Finding)
    : ICommand<PostReviewFindingResponse>;
