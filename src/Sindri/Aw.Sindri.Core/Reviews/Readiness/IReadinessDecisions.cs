using Aw.Kernel;

namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>
/// The private, append-only record of readiness decisions (issue 5222, PR 2), keyed by input digest: one record per distinct
/// input, never rewritten. Owner-only on disk.
/// </summary>
public interface IReadinessDecisions
{
    /// <summary>Appends the decision unless one with the same input digest is already recorded.</summary>
    /// <param name="decision">The decision.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when this call appended it, false when it was already there, or SND-READY-004.</returns>
    public ValueTask<Result<bool>> Append(ReadinessDecision decision, CancellationToken cancellationToken);
}
