using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.PostReviewFinding;

/// <summary>
/// Posts one finding of a review as a comment on its line, for the owner's press in the app only (issue 6742). The comment carries a hidden marker made from
/// the finding, not from the text posted, so a second press, a lost answer or an edit posts nothing more; one post at a time per marker, because the forge
/// reads and then writes. A text that holds a secret is refused, never changed. A head that moved sends nothing.
/// </summary>
/// <param name="callers">The caller.</param>
/// <param name="links">Finds the pull request.</param>
/// <param name="pulls">The forge port.</param>
/// <param name="scrubber">Says whether the text holds a secret.</param>
internal sealed class PostReviewFindingService(ICallerContextAccessor callers, ReviewPullLinks links, IPullRequests pulls, ITextScrubber scrubber)
    : IService<PostReviewFindingRequest, PostReviewFindingResponse>
{
    private const string What = "posting a review comment";

    // why: two views or a switch of pull request press twice; a few turns shared by all markers need no cleanup
    private static readonly SemaphoreSlim[] _turns = [.. Enumerable.Range(0, 32).Select(static _ => new SemaphoreSlim(1, 1))];

    public async ValueTask<Result<PostReviewFindingResponse>> Handle(PostReviewFindingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var text = request.Text.Trim();
        if (Refusal(text) is { } refused)
        {
            return refused;
        }

        var found = await links.Find(request.Owner, request.Repo, request.Number, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var comment = new PullReviewComment(request.Path, request.Line, text);
        var review = new PullReview(found.Value.Link, request.Head, PullReviewVerdict.Comment, string.Empty, [comment], Marker(found.Value.Link, request));
        return await Send(review, cancellationToken).ConfigureAwait(false);
    }

    private Error? Refusal(string text) =>
        OwnerCaller.RefusalUnlessPerson(callers, What)
        ?? (callers.Current is { Terminal: true } ? SindriErrors.AuthRefused.With(What + " is for a press in the app") : null)
        ?? (string.Equals(scrubber.Scrub(text), text, StringComparison.Ordinal) ? null : NotPosted("The text holds something that looks like a secret. Edit it first."));

    private async ValueTask<Result<PostReviewFindingResponse>> Send(PullReview review, CancellationToken cancellationToken)
    {
        var turn = _turns[(uint)string.GetHashCode(review.Marker, StringComparison.Ordinal) % _turns.Length];
        await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var outcome = await pulls.SubmitReview(review, cancellationToken).ConfigureAwait(false);
            if (outcome.IsSuccess)
            {
                return Told(outcome.Value);
            }

            // why: the forge may have taken the comment before the answer was lost, so this is no refusal; the next press reads the marker first
            return string.Equals(outcome.Error.Code, SindriErrors.ForgeUnavailable.Code, StringComparison.Ordinal)
                ? new PostReviewFindingResponse(Already: false, Unsure: true)
                : outcome.Error;
        }
        finally
        {
            _ = turn.Release();
        }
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
