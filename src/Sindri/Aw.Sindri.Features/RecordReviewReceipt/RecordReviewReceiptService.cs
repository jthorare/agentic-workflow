using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Features.RecordReviewReceipt;

/// <summary>
/// Builds the receipt from what Sindri knows and the forge says, never from the caller (issue 5222, position 03). The reviewer is the
/// session id the host reported for the caller's launch; a human, an owner-started session or a launch with no reported id is refused.
/// Authors stay unverified until commits name their session (owner question q8), so the decision holds on every receipt for now.
/// </summary>
internal sealed class RecordReviewReceiptService(ICallerContextAccessor callers, ILaunchViews launches, ILaunchFiles launchFiles, IPullRequests pulls, IReviewReceipts receipts)
    : IService<RecordReviewReceiptRequest, RecordReviewReceiptResponse>
{
    public async ValueTask<Result<RecordReviewReceiptResponse>> Handle(RecordReviewReceiptRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var reviewer = await Reviewer(request.Secret, cancellationToken).ConfigureAwait(false);
        if (reviewer.IsError)
        {
            return reviewer.Error;
        }

        var observed = await pulls.Observe(request.Link, cancellationToken).ConfigureAwait(false);
        if (observed.IsError)
        {
            return observed.Error;
        }

        var files = await pulls.Files(request.Link, cancellationToken).ConfigureAwait(false);
        var target = observed.Value.Target;
        if (target.MergeBase is not { } mergeBase || (files.IsSuccess ? PullDiff.Digest(files.Value) : null) is not { } diff)
        {
            return SindriErrors.ReadyReceiptKeysUnreadable.With(target.MergeBase is null ? "the merge base is unreadable" : "the diff is unreadable");
        }

        var receipt = ReviewReceipts.Seal(target, mergeBase, diff, reviewer.Value, request.Findings ?? []);
        var appended = await receipts.Append(receipt, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : new RecordReviewReceiptResponse(receipt, appended.Value);
    }

    // why: an open launch id alone is guessable by any local process; the launch secret proves the caller is that launch's session
    private async ValueTask<Result<ReceiptReviewer>> Reviewer(Core.Launches.LaunchSecret? secret, CancellationToken cancellationToken)
    {
        if (callers.Current is not { Class: CallerClass.Session, Launch: { } launch })
        {
            return SindriErrors.ReadyReceiptRefused.With("the caller is not a session Sindri launched");
        }

        var proven = secret is { } proof ? launchFiles.Verify(launch, proof) : SindriErrors.AuthLaunchSecret.With("a receipt needs the launch secret (X-Sindri-Launch-Secret)");
        if (proven.IsError)
        {
            return proven.Error;
        }

        var row = await launches.Get(launch, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        return row.Value is { ReportedSessionId: { } reported } launched
            ? new ReceiptReviewer(reported.Value, launched.Target.Value)
            : SindriErrors.ReadyReceiptRefused.With("the launch has no session id reported by its host");
    }
}
