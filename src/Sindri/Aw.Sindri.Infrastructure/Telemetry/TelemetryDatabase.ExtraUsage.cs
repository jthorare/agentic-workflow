using Aw.Kernel;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Telemetry;

internal sealed partial class TelemetryDatabase : IExtraUsageStore
{
    public Task<Result<ExtraUsageAsk>> RefusedAsync(LaunchId launch, long neededMicroUsd, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Result<IReadOnlyList<ExtraUsageAsk>>> ListAsync(DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Result<ExtraUsageAsk>> DecideAsync(ExtraUsageDecision decision, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
}
