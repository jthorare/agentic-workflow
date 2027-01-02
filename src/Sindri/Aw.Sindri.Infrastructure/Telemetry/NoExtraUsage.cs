using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Telemetry;

/// <summary>The asks of a Sindri without the model proxy: no request is counted, so none can reach the cap.</summary>
internal sealed class NoExtraUsage : IExtraUsageStore
{
    /// <inheritdoc/>
    public Task<Result<ExtraUsageAsk>> RefusedAsync(LaunchId launch, long neededMicroUsd, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult<Result<ExtraUsageAsk>>(SindriErrors.QuotaUnknown.With("the model proxy is off"));

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<ExtraUsageAsk>>> ListAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult(Results.Success<IReadOnlyList<ExtraUsageAsk>>([]));

    /// <inheritdoc/>
    public Task<Result<ExtraUsageAsk>> DecideAsync(ExtraUsageDecision decision, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult<Result<ExtraUsageAsk>>(SindriErrors.ExtraUsageUnknown.With("the model proxy is off"));
}
