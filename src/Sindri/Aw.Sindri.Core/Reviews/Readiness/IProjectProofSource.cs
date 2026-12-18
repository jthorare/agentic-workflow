using Aw.Kernel;

namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>
/// Reads the proof entries for a pull request's project: this pull request's own, merged siblings' (only those merged into
/// the request's base) and open sibling assignments.
/// </summary>
public interface IProjectProofSource
{
    /// <summary>Reads the entries.</summary>
    /// <param name="request">The exact target.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The entries, or an error when they can't be read.</returns>
    public ValueTask<Result<IReadOnlyList<ProofEntry>>> Read(ProjectProofRequest request, CancellationToken cancellationToken);
}
