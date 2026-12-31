using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.SubmitPullReview;

/// <summary>
/// Submits a pull request review verdict (Approve, Request Changes, or Comment) pinned to the expected head SHA (owner decision D4).
/// Enforces owner-person caller authorization (refusing sessions, Mate, and Terminal callers), lease ownership, repo-sync allow-listing via <see cref="ReviewPullLinks"/>,
/// 40-char lowercase hex head validation, <see cref="ITextScrubber"/> secret refusal, deterministic per-verdict idempotency markers under a 32-slot turn lock,
/// and ledger auditing via <c language="text">review.submitted</c>.
/// </summary>
internal sealed class SubmitPullReviewService(
    ICallerContextAccessor callers,
    ReviewPullLinks links,
    IPullRequests pulls,
    ITextScrubber scrubber,
    ReviewSubmittedRecorder recorder) : IService<SubmitPullReviewRequest, SubmitPullReviewResponse>
{
    private const string What = "submitting a pull request review";
    private const int MaxBody = 65536;
    private const string ForgeRateLimitedPrefix = "AW-FORGE-006:";
    private const string ForgeRejectedPrefix = "AW-FORGE-007:";

    // why: a double-tap or two views submitting the same review wait on one slot so the forge reads and writes in order
    private static readonly ReviewTurns _turns = new();
    private static readonly JsonElement _trueElement = JsonElement.Parse("true");

    public async ValueTask<Result<SubmitPullReviewResponse>> Handle(SubmitPullReviewRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessAppPerson(callers, What) is { } refused)
        {
            return refused;
        }

        var parsed = ParseInput(request);
        if (parsed.IsError)
        {
            return parsed.Error;
        }

        var input = parsed.Value;
        if (input.Body.Length > 0 && !string.Equals(scrubber.Scrub(input.Body), input.Body, StringComparison.Ordinal))
        {
            return SindriErrors.ReviewSecretRefused.With("The review text holds something that looks like a secret. Edit it first.");
        }

        if (!recorder.HasLease)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var found = await links.Find(request.Owner, request.Repo, request.Number, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var marker = Marker(found.Value.Link, input);
        var review = new PullReview(found.Value.Link, input.Head, input.Verdict, input.Body, [], marker);
        var pullRef = string.Create(CultureInfo.InvariantCulture, $"{found.Value.Slug}#{request.Number}");
        // why: RefusalUnlessAppPerson guaranteed callers.Current is non-null
        var submission = new Submission(review, pullRef, input.VerdictName, callers.Current!.Actor);
        return await Send(submission, cancellationToken).ConfigureAwait(false);
    }

    private static Result<Validated> ParseInput(SubmitPullReviewRequest request)
    {
        if (HasBadTarget(request))
        {
            return SindriErrors.ReviewSubmitInvalid.With("Name the pull request's owner, repository, and number.");
        }

        if (!IsLowerHexSha(request.ExpectedHead))
        {
            return SindriErrors.ReviewSubmitInvalid.With("The expectedHead must be a 40-character lowercase hex commit SHA.");
        }

        if (ParseVerdict(request.Verdict) is not { } verdict)
        {
            return SindriErrors.ReviewSubmitInvalid.With("Verdict must be 'approve', 'request_changes', or 'comment'.");
        }

        var body = ParseBody(request.Body, verdict.Kind);
        return body.IsError
            ? body.Error
            : new Validated(request.ExpectedHead, verdict.Kind, verdict.Canonical, body.Value, request.ClientRequestId?.Trim());
    }

    private static bool HasBadTarget(SubmitPullReviewRequest request) =>
        string.IsNullOrWhiteSpace(request.Owner) || string.IsNullOrWhiteSpace(request.Repo) || request.Number < 1;

    private static Result<string> ParseBody(string? raw, PullReviewVerdict verdict)
    {
        var body = (raw ?? string.Empty).Trim();
        if (body.Length > MaxBody)
        {
            return SindriErrors.ReviewSubmitInvalid.With($"The review body holds at most {MaxBody.ToString(CultureInfo.InvariantCulture)} characters.");
        }

        return verdict != PullReviewVerdict.Approve && body.Length == 0
            ? SindriErrors.ReviewSubmitInvalid.With("A review body is required when requesting changes or commenting.")
            : body;
    }

    private static bool IsLowerHexSha(string? value) =>
        value is { Length: 40 } head && head.All(static c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    private static (PullReviewVerdict Kind, string Canonical)? ParseVerdict(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "approve" => (PullReviewVerdict.Approve, "approve"),
            "request_changes" or "request-changes" or "requestchanges" => (PullReviewVerdict.RequestChanges, "request-changes"),
            "comment" => (PullReviewVerdict.Comment, "comment"),
            _ => null,
        };

    private ValueTask<Result<SubmitPullReviewResponse>> Send(Submission submission, CancellationToken cancellationToken) =>
        _turns.Run(
            submission.Review.Marker,
            async () =>
            {
                // why: once inside the turn, detach from the caller's HTTP disconnect token so an in-flight GitHub POST is still read and audited
                var outcome = await pulls.SubmitReview(submission.Review, CancellationToken.None).ConfigureAwait(false);
                return outcome.IsError
                    ? await MapForgeError(submission, outcome.Error).ConfigureAwait(false)
                    : await MapOutcome(submission, outcome.Value).ConfigureAwait(false);
            },
            cancellationToken);

    private async ValueTask<Result<SubmitPullReviewResponse>> MapOutcome(Submission submission, PullReviewOutcome outcome)
    {
        switch (outcome)
        {
            case PullReviewOutcome.Posted:
                await Audit(submission, "posted").ConfigureAwait(false);
                return new SubmitPullReviewResponse(Already: false);
            case PullReviewOutcome.AlreadyDelivered:
                await Audit(submission, "already-delivered").ConfigureAwait(false);
                return new SubmitPullReviewResponse(Already: true);
            case PullReviewOutcome.HeadMoved:
                return SindriErrors.ReviewHeadMoved.With("The pull request has newer commits; reload and review the latest head before submitting.");
            case PullReviewOutcome.LineRejected:
            default:
                return SindriErrors.ReviewRejected.With("GitHub refused the review submission.");
        }
    }

    private async ValueTask<Result<SubmitPullReviewResponse>> MapForgeError(Submission submission, Error error)
    {
        if (string.Equals(error.Code, SindriErrors.ForgeUnavailable.Code, StringComparison.Ordinal))
        {
            if (error.Message.StartsWith(ForgeRateLimitedPrefix, StringComparison.Ordinal))
            {
                return error;
            }

            await Audit(submission, "unsure").ConfigureAwait(false);
            return SindriErrors.ReviewSubmitUnavailable
                .With("GitHub did not answer; the review may or may not have been submitted.")
                .WithExtension("unsure", _trueElement);
        }

        return string.Equals(error.Code, SindriErrors.ForgeRefused.Code, StringComparison.Ordinal)
            && error.Message.StartsWith(ForgeRejectedPrefix, StringComparison.Ordinal)
            ? SindriErrors.ReviewRejected.With(error.Message)
            : error;
    }

    private ValueTask Audit(Submission submission, string outcome) =>
        recorder.Record(
            new ReviewSubmitted(submission.Actor, submission.Pull, submission.VerdictName, submission.Review.ExpectedHead, outcome),
            submission.Review.Marker,
            CancellationToken.None);

    private static string Marker(string link, Validated input)
    {
        var scope = !string.IsNullOrEmpty(input.ClientRequestId)
            ? "req:" + input.ClientRequestId
            : "body:" + TextDigests.Sha256Hex(input.Body);
        var key = string.Join('\n', link, input.Head, input.VerdictName, scope);
        return "sindri.review:" + TextDigests.Sha256Hex(key)[..32];
    }

    private sealed record Validated(string Head, PullReviewVerdict Verdict, string VerdictName, string Body, string? ClientRequestId);

    private sealed record Submission(PullReview Review, string Pull, string VerdictName, string Actor);
}
