using Aw.Sindri.Features.PostReviewFinding;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /sindri/reviews/{owner}/{repo}/{number}/comment.</summary>
/// <param name="Head">The commit the finding was made for.</param>
/// <param name="Path">The file.</param>
/// <param name="Line">The line in the new file.</param>
/// <param name="Text">The comment to post.</param>
/// <param name="Finding">The finding's own words.</param>
internal sealed record ReviewFindingBody(string Head, string Path, int Line, string Text, string Finding)
{
    internal PostReviewFindingRequest ToRequest(string owner, string repo, int number) => new(owner, repo, number, Head, Path, Line, Text, Finding);
}
