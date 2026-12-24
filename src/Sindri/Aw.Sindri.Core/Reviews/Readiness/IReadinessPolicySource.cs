using Aw.Kernel;

namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>Reads the review readiness policy. No policy is <see cref="ReadinessPolicy.Unconfigured"/>, which holds every decision.</summary>
public interface IReadinessPolicySource
{
    /// <summary>Reads the policy.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The policy, or SND-READY-001 for an unreadable or invalid one.</returns>
    public ValueTask<Result<ReadinessPolicy>> Read(CancellationToken cancellationToken);
}
