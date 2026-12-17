using Aw.Kernel;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

/// <summary>The receipt store (stub: red commit).</summary>
internal sealed class FileReviewReceipts(ISindriHome home) : IReviewReceipts, IDisposable
{
    private readonly string _root = Path.Combine(home.Path, "reviews", "receipts");

    public void Dispose() => _ = _root;

    public ValueTask<Result<ReviewReceipt?>> Newest(long repoId, int number, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<bool>> Append(ReviewReceipt receipt, CancellationToken cancellationToken) => throw new NotSupportedException();
}
