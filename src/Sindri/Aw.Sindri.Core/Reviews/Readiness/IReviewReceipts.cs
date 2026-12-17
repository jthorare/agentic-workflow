using Aw.Kernel;

namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>Finds the newest independent review receipt for a pull request (issue 5222, position 03 writes them).</summary>
public interface IReviewReceipts
{
    /// <summary>Finds the newest receipt for the pull request, whatever head it reviewed; the decision checks its key.</summary>
    /// <param name="repoId">The repository's immutable forge id.</param>
    /// <param name="number">The pull request number.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The receipt, null when none, or the error (SND-READY-003 while no store is registered).</returns>
    public ValueTask<Result<ReviewReceipt?>> Newest(long repoId, int number, CancellationToken cancellationToken);
}
