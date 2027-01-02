using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Billing;

/// <summary>Keeps the launches that reached the daily cap and the owner's answers (port).</summary>
public interface IExtraUsageStore
{
    /// <summary>Records a request that did not fit the cap.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="neededMicroUsd">The most the request can cost.</param>
    /// <param name="now">The time.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The ask, as <see cref="ExtraUsageAsk.Refused"/> says; its <see cref="ExtraUsageAsk.AskedAt"/> is <paramref name="now"/> when the owner is asked anew. SND-QUOTA-002 when it can't be kept.</returns>
    public Task<Result<ExtraUsageAsk>> RefusedAsync(LaunchId launch, long neededMicroUsd, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Today's asks, the oldest first, each as it stands at <paramref name="now"/>.</summary>
    /// <param name="now">The time.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The asks, or SND-QUOTA-002.</returns>
    public Task<Result<IReadOnlyList<ExtraUsageAsk>>> ListAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Records the owner's answer. An approval replaces the launch's unused one, and lets one request past the cap. A pause refuses every request of the launch until the next UTC day.</summary>
    /// <param name="decision">The answer.</param>
    /// <param name="now">The time.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The ask, SND-QUOTA-004 when the launch has none today, SND-CLI-003 for an approval that is too small, or SND-QUOTA-002.</returns>
    public Task<Result<ExtraUsageAsk>> DecideAsync(ExtraUsageDecision decision, DateTimeOffset now, CancellationToken cancellationToken);
}
