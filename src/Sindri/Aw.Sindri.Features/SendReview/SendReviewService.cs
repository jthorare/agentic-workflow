using System.Diagnostics;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.SendReview;

/// <summary>
/// Sends the verdict, the text and the line comments as one GitHub review (issue 3099), with the login Sindri holds. The forge posts only while the PR's
/// head is the one the person read, and the review's id goes along as a hidden marker, so the same review posts once.
/// </summary>
/// <param name="callers">The caller.</param>
/// <param name="links">Finds the pull request among the synced ones.</param>
/// <param name="pulls">The forge port.</param>
/// <param name="scrubber">Says whether a text holds a secret.</param>
/// <param name="gate">Keeps two sends from running side by side.</param>
internal sealed class SendReviewService(ICallerContextAccessor callers, ReviewPullLinks links, IPullRequests pulls, ITextScrubber scrubber, ReviewSendGate gate) : IService<SendReviewRequest, SendReviewResponse>
{
    private const string What = "sending a review";

    public async ValueTask<Result<SendReviewResponse>> Handle(SendReviewRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Refusal(request) is { } refused)
        {
            return refused;
        }

        var link = await links.Find(request.Owner, request.Repo, request.Number, cancellationToken).ConfigureAwait(false);
        if (link.IsError)
        {
            return link.Error;
        }

        var review = new PullReview(link.Value.Link, request.Head, VerdictOf(request.Verdict), request.Body ?? string.Empty,
            [.. (request.Comments ?? []).Select(c => new PullReviewComment(c.Path, c.Line, c.Body))], "sindri.review:" + request.Send);
        var outcome = await gate.Alone(() => pulls.SubmitReview(review, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (outcome.IsSuccess)
        {
            return new SendReviewResponse(Word(outcome.Value));
        }

        // why: the forge may have taken the review before the answer was lost, so this is no refusal; the next press reads the marker first
        return string.Equals(outcome.Error.Code, SindriErrors.ForgeUnavailable.Code, StringComparison.Ordinal)
            ? new SendReviewResponse("unsure")
            : outcome.Error;
    }

    // why: it publishes in the owner's name, so only their press in the app sends; text is refused, never silently altered
    private Error? Refusal(SendReviewRequest request) =>
        OwnerCaller.RefusalUnlessOwner(callers, What)
        ?? (callers.Current is { Terminal: true } ? SindriErrors.AuthRefused.With(What + " is for a press in the app") : null)
        ?? ((request.Comments ?? []).Select(static c => c.Body).Prepend(request.Body ?? string.Empty).All(Clean)
            ? null
            : SindriErrors.ReviewCommentNotPosted.With("Not sent: the text holds something that looks like a secret. Edit it first."));

    private bool Clean(string text) => string.Equals(scrubber.Scrub(text), text, StringComparison.Ordinal);

    private static PullReviewVerdict VerdictOf(string verdict) => verdict switch
    {
        "approve" => PullReviewVerdict.Approve,
        "request-changes" => PullReviewVerdict.RequestChanges,
        "comment" => PullReviewVerdict.Comment,
        _ => throw new UnreachableException($"the validator refuses the verdict {verdict}"),
    };

    private static string Word(PullReviewOutcome outcome) => outcome switch
    {
        PullReviewOutcome.Posted => "sent",
        PullReviewOutcome.AlreadyDelivered => "already-sent",
        PullReviewOutcome.HeadMoved => "moved",
        PullReviewOutcome.LineRejected => "line-refused",
        _ => throw new UnreachableException($"review outcome {outcome} has no word"),
    };
}
