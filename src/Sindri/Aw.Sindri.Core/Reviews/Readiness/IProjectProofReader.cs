using Aw.Kernel;

namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>
/// Reads the project proof for one exact target (issue 5222, plan position 08): per requirement of the frozen scope, whether
/// this pull request proves it. The readiness decision (position 02) folds its reason codes in verbatim. Until a reader is
/// registered the decision holds with PROOF-READER-UNAVAILABLE: missing proof holds until its producer exists.
/// </summary>
public interface IProjectProofReader
{
    /// <summary>Reads the proof for the target. A proof taken at another head or base says so with PROOF-STALE-HEAD or PROOF-STALE-BASE.</summary>
    /// <param name="request">The exact target.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The proof, or the error (SND-READY-002 when no reader is registered).</returns>
    public ValueTask<Result<ProjectProof>> Read(ProjectProofRequest request, CancellationToken cancellationToken);
}
