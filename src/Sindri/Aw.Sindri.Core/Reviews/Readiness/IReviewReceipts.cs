using Aw.Kernel;

namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>The independent review receipts of pull requests (issue 5222, position 03): append-only, newest wins.</summary>
public interface IReviewReceipts
{
    /// <summary>Finds the newest receipt for the pull request, whatever head it reviewed; the decision checks its key.</summary>
    /// <param name="repoId">The repository's immutable forge id.</param>
    /// <param name="number">The pull request number.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The receipt, null when none, or the error (SND-READY-003 while no store is registered).</returns>
    public ValueTask<Result<ReviewReceipt?>> Newest(long repoId, int number, CancellationToken cancellationToken);

    /// <summary>Appends a receipt once; the same receipt digest twice is one line.</summary>
    /// <param name="receipt">The receipt Sindri built.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when this call appended it, false when it was already there, or the error.</returns>
    public ValueTask<Result<bool>> Append(ReviewReceipt receipt, CancellationToken cancellationToken);
}
