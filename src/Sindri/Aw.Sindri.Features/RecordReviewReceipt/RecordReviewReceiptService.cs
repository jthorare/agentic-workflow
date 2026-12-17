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
#pragma warning disable CS9113 // red commit: the secret check comes in the green one
internal sealed class RecordReviewReceiptService(ICallerContextAccessor callers, ILaunchViews launches, ILaunchFiles launchFiles, IPullRequests pulls, IReviewReceipts receipts)
#pragma warning restore CS9113
    : IService<RecordReviewReceiptRequest, RecordReviewReceiptResponse>
{
    public async ValueTask<Result<RecordReviewReceiptResponse>> Handle(RecordReviewReceiptRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var reviewer = await Reviewer(cancellationToken).ConfigureAwait(false);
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

    private async ValueTask<Result<ReceiptReviewer>> Reviewer(CancellationToken cancellationToken)
    {
        if (callers.Current is not { Class: CallerClass.Session, Launch: { } launch })
        {
            return SindriErrors.ReadyReceiptRefused.With("the caller is not a session Sindri launched");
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
