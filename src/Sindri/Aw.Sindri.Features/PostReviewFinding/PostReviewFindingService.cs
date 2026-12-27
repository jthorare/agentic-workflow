using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Features.SendReviewFix;

namespace Aw.Sindri.Features.PostReviewFinding;

/// <summary>
/// Posts one finding of a review as a comment on its line, for a person's press only (issue 6742). The comment carries a hidden marker made from the
/// finding, not from the text posted, so a second press, a lost answer or an edit posts nothing more. A head that moved sends nothing.
/// </summary>
/// <param name="callers">The caller.</param>
/// <param name="links">Finds the pull request.</param>
/// <param name="pulls">The forge port.</param>
internal sealed class PostReviewFindingService(ICallerContextAccessor callers, ReviewPullLinks links, IPullRequests pulls)
    : IService<PostReviewFindingRequest, PostReviewFindingResponse>
{
    public async ValueTask<Result<PostReviewFindingResponse>> Handle(PostReviewFindingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller || !OwnerCaller.IsPerson(caller))
        {
            return SindriErrors.AuthRefused.With("posting a review comment is for a person's press in the app");
        }

        var found = await links.Find(request.Owner, request.Repo, request.Number, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var comment = new PullReviewComment(request.Path, request.Line, request.Text.Trim());
        var review = new PullReview(found.Value.Link, request.Head, PullReviewVerdict.Comment, string.Empty, [comment], Marker(found.Value.Link, request));
        var outcome = await pulls.SubmitReview(review, cancellationToken).ConfigureAwait(false);
        if (outcome.IsError)
        {
            // why: the forge may have taken the comment before the answer was lost, so this is no refusal; the next press reads the marker first
            return string.Equals(outcome.Error.Code, SindriErrors.ForgeUnavailable.Code, StringComparison.Ordinal)
                ? new PostReviewFindingResponse(Already: false, Unsure: true)
                : outcome.Error;
        }

        return Told(outcome.Value);
    }

    private static Result<PostReviewFindingResponse> Told(PullReviewOutcome outcome) => outcome switch
    {
        PullReviewOutcome.Posted => new PostReviewFindingResponse(Already: false),
        PullReviewOutcome.AlreadyDelivered => new PostReviewFindingResponse(Already: true),
        PullReviewOutcome.HeadMoved => NotPosted("the pull request has newer commits; run the review again"),
        PullReviewOutcome.LineRejected => NotPosted("GitHub refused the comment on that line"),
        _ => NotPosted("GitHub didn't take the comment"),
    };

    private static Error NotPosted(string why) => SindriErrors.ReviewCommentNotPosted.With("Not posted: " + why);

    private static string Marker(string link, PostReviewFindingRequest request)
    {
        var finding = string.Join('\n', link, request.Path, request.Line.ToString(System.Globalization.CultureInfo.InvariantCulture), request.Finding);
        return "sindri.finding:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(finding)))[..32];
    }
}
