using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.PostOwnerReview;

/// <summary>
/// Posts one review as the owner through the owner's own forge client (PR review page spec §8.3): the caller is a human (a session is SND-AUTH-002), the PR is one Context holds, the head is the one the
/// reviewer read (SND-REVIEW-011), approving one's own PR is refused, and the marker 'owner-review:&lt;key&gt;' makes a retry post once. No line comments and no confirm token yet.
/// </summary>
/// <param name="callers">The caller.</param>
/// <param name="facts">The stored PR records.</param>
/// <param name="owner">The owner's forge client.</param>
internal sealed partial class PostOwnerReviewService(ICallerContextAccessor callers, IReviewFacts facts, IOwnerReviews owner) : IService<PostOwnerReviewRequest, PostOwnerReviewResponse>
{
    private const int MaxBody = 20000;

    public async ValueTask<Result<PostOwnerReviewResponse>> Handle(PostOwnerReviewRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current?.Class is not CallerClass.Human)
        {
            return SindriErrors.AuthRefused.With("posting a review is the owner's, not a session's");
        }

        if (Problem(request) is { } problem)
        {
            return SindriErrors.InvalidInput.With(problem);
        }

        var read = await facts.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var slug = $"{request.Owner}/{request.Repo}";
        var record = read.Value.Pulls.FirstOrDefault(p => string.Equals(p.Repo, slug, StringComparison.OrdinalIgnoreCase) && p.Number == request.Number);
        return record?.Url is { } link ? await Post(request, link, cancellationToken).ConfigureAwait(false) : SindriErrors.ReviewPrNotFound.With(string.Create(CultureInfo.InvariantCulture, $"{slug}#{request.Number}: PR not found"));
    }

    private static string? Problem(PostOwnerReviewRequest request) =>
        request.Number < 1 ? "the PR number is 1 or more"
        : request.Verdict is not ("approve" or "request-changes") ? "the verdict is approve or request-changes"
        : !HeadShape.IsMatch(request.Head) ? "the head is 40 hex digits"
        : !KeyShape.IsMatch(request.RetryKey) ? "the retry key is 1 to 64 letters, digits, '.', '_' or '-'"
        : request.Body.Length > MaxBody ? $"the text is at most {MaxBody} characters"
        : request.Verdict == "request-changes" && string.IsNullOrWhiteSpace(request.Body) ? "a change request needs its text"
        : null;

    private async ValueTask<Result<PostOwnerReviewResponse>> Post(PostOwnerReviewRequest request, string link, CancellationToken cancellationToken)
    {
        var self = await owner.Self(cancellationToken).ConfigureAwait(false);
        if (self.IsError)
        {
            return self.Error;
        }

        var view = await owner.Get(link, cancellationToken).ConfigureAwait(false);
        if (view.IsError)
        {
            return view.Error;
        }

        if (request.Verdict == "approve" && string.Equals(view.Value.Author, self.Value, StringComparison.OrdinalIgnoreCase))
        {
            return SindriErrors.InvalidInput.With("You can't approve your own PR: GitHub takes a comment only");
        }

        var marker = "owner-review:" + request.RetryKey;
        var verdict = request.Verdict == "approve" ? PullReviewVerdict.Approve : PullReviewVerdict.RequestChanges;
        var posted = await owner.SubmitReview(new PullReview(link, request.Head, verdict, request.Body, [], marker), cancellationToken).ConfigureAwait(false);
        if (posted.IsError)
        {
            return posted.Error;
        }

        return posted.Value switch
        {
            PullReviewOutcome.Posted => new PostOwnerReviewResponse("posted", marker),
            PullReviewOutcome.AlreadyDelivered => new PostOwnerReviewResponse("alreadyDelivered", marker),
            PullReviewOutcome.HeadMoved => SindriErrors.ReviewHeadMoved.With("The PR's head moved since you read it. Reload the page and review again."),
            PullReviewOutcome.LineRejected => SindriErrors.ForgeRefused.With("GitHub refused the review"),
            _ => SindriErrors.ForgeRefused.With("GitHub didn't take the review"),
        };
    }

    [GeneratedRegex("^[0-9a-fA-F]{40}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HeadShape { get; }

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex KeyShape { get; }
}
