using Aw.Kernel;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

internal sealed class UnavailableReviewReceipts : IReviewReceipts
{
    public ValueTask<Result<ReviewReceipt?>> Newest(long repoId, int number, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Failure<ReviewReceipt?>(Core.SindriErrors.ReadyReceiptsUnavailable.With("no review receipt store is registered yet (issue 5222, position 03)")));

    public ValueTask<Result<bool>> Append(ReviewReceipt receipt, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Failure<bool>(Core.SindriErrors.ReadyReceiptsUnavailable.With("no review receipt store is registered yet (issue 5222, position 03)")));
}
