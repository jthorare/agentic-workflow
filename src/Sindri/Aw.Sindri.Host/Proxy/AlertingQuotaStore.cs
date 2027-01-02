using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.ExtraUsage;

namespace Aw.Sindri.Host.Proxy;

/// <summary>The proxy's quota store that also asks the owner when a request does not fit the daily cap (issue 5696). The request is refused either way; the agent tries it again.</summary>
/// <param name="inner">The store.</param>
/// <param name="scopes">Where the refusal's service comes from: the proxy lives as long as the process, the service does not.</param>
/// <param name="logger">Where a failed ask goes.</param>
internal sealed partial class AlertingQuotaStore(IQuotaLedgerStore inner, IServiceScopeFactory scopes, ILogger<AlertingQuotaStore> logger) : IQuotaLedgerStore
{
    public async Task<Result<QuotaReservation>> ReserveAsync(string run, long worstMicroUsd, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var reserved = await inner.ReserveAsync(run, worstMicroUsd, now, cancellationToken).ConfigureAwait(false);
        if (reserved.IsError && string.Equals(reserved.Error.Code, SindriErrors.QuotaCapReached.Code, StringComparison.Ordinal))
        {
            await Ask(new RecordCapRefusalRequest(LaunchId.From(run), worstMicroUsd), cancellationToken).ConfigureAwait(false);
        }

        return reserved;
    }

    public Task<bool> HeartbeatAsync(QuotaReservationId id, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        inner.HeartbeatAsync(id, now, cancellationToken);

    public Task<bool> SettleCallAsync(QuotaReservationId id, ProxyCallRecord call, CancellationToken cancellationToken) =>
        inner.SettleCallAsync(id, call, cancellationToken);

    public Task<bool> SettleAsync(QuotaReservationId id, long actualMicroUsd, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        inner.SettleAsync(id, actualMicroUsd, now, cancellationToken);

    public Task<bool> AbortedAsync(QuotaReservationId id, long actualMicroUsd, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        inner.AbortedAsync(id, actualMicroUsd, now, cancellationToken);

    public Task<int> ReconcileOnStartupAsync(DateTimeOffset now, CancellationToken cancellationToken = default) =>
        inner.ReconcileOnStartupAsync(now, cancellationToken);

    private async Task Ask(RecordCapRefusalRequest request, CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var asked = await scope.ServiceProvider.GetRequiredService<IService<RecordCapRefusalRequest, ExtraUsageAsk>>().Handle(request,
                cancellationToken).ConfigureAwait(false);
            if (asked.IsError)
            {
                LogNotAsked(logger, request.Launch.Value, asked.Error.Code, asked.Error.Message);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The owner was not asked about {LaunchId} at the daily cap: {Code} {Detail}")]
    private static partial void LogNotAsked(ILogger logger, string launchId, string code, string detail);
}
