using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Features.RecordReviewReceipt;

/// <summary>Builds and appends the receipt (stub: red commit).</summary>
#pragma warning disable CS9113 // red commit: the ports are used once the service is written
internal sealed class RecordReviewReceiptService(ICallerContextAccessor callers, ILaunchViews launches, IPullRequests pulls, IReviewReceipts receipts)
#pragma warning restore CS9113
    : IService<RecordReviewReceiptRequest, RecordReviewReceiptResponse>
{
    public ValueTask<Result<RecordReviewReceiptResponse>> Handle(RecordReviewReceiptRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
}
