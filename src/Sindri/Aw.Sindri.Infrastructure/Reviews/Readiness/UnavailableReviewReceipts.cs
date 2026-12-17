using Aw.Kernel;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

internal sealed class UnavailableReviewReceipts : IReviewReceipts
{
    public ValueTask<Result<ReviewReceipt?>> Newest(long repoId, int number, CancellationToken cancellationToken) =>
        throw new NotSupportedException("red: receipts stub");
}
