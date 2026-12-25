using System.Diagnostics;
using System.Globalization;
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
/// <param name="repos">The synced repos.</param>
/// <param name="facts">The stored PR records.</param>
/// <param name="pulls">The forge port.</param>
/// <param name="scrubber">Takes secrets out of what goes to GitHub.</param>
/// <param name="gate">Keeps two sends from running side by side.</param>
internal sealed class SendReviewService(ICallerContextAccessor callers, IReviewRepos repos, IReviewFacts facts, IPullRequests pulls, ITextScrubber scrubber, ReviewSendGate gate) : IService<SendReviewRequest, SendReviewResponse>
{
    public async ValueTask<Result<SendReviewResponse>> Handle(SendReviewRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "sending a review (it posts on GitHub in your name)") is { } refusal)
        {
            return refusal;
        }

        var link = await Link(request, cancellationToken).ConfigureAwait(false);
        if (link.IsError)
        {
            return link.Error;
        }

        var review = new PullReview(link.Value, request.Head, VerdictOf(request.Verdict), scrubber.Scrub(request.Body ?? string.Empty),
            [.. (request.Comments ?? []).Select(c => new PullReviewComment(c.Path, c.Line, scrubber.Scrub(c.Body)))], "sindri.review:" + request.Send);
        var outcome = await gate.Alone(() => pulls.SubmitReview(review, cancellationToken), cancellationToken).ConfigureAwait(false);
        return outcome.IsError ? outcome.Error : new SendReviewResponse(Word(outcome.Value));
    }

    private async ValueTask<Result<string>> Link(SendReviewRequest request, CancellationToken cancellationToken)
    {
        var slug = $"{request.Owner}/{request.Repo}";
        var synced = await repos.Synced(cancellationToken).ConfigureAwait(false);
        if (synced.IsError)
        {
            return synced.Error;
        }

        if (!synced.Value.Contains(slug, StringComparer.OrdinalIgnoreCase))
        {
            return SindriErrors.ReviewNotSynced.With($"Sindri doesn't sync {slug}. Add it to context.sources.github.repos.");
        }

        var read = await facts.ReadPulls(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var record = read.Value.Pulls.FirstOrDefault(p => string.Equals(p.Repo, slug, StringComparison.OrdinalIgnoreCase) && p.Number == request.Number);
        return record?.Url is { } link ? link : SindriErrors.ReviewPrNotFound.With($"{slug}#{request.Number.ToString(CultureInfo.InvariantCulture)}: PR not found");
    }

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
