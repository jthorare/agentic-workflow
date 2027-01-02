using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Features.ExtraUsage;

/// <summary>Asks the owner once about a launch whose request did not fit the daily cap.</summary>
/// <param name="store">Keeps the ask.</param>
/// <param name="log">Writes 'quota.alert'.</param>
/// <param name="clock">The time.</param>
internal sealed class RecordCapRefusalService(IExtraUsageStore store, ExtraUsageLog log, TimeProvider clock)
    : IService<RecordCapRefusalRequest, ExtraUsageAsk>
{
    public async ValueTask<Result<ExtraUsageAsk>> Handle(RecordCapRefusalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var kept = await store.RefusedAsync(request.Launch, request.NeededMicroUsd, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (kept.IsError || kept.Value.State != ExtraUsageState.Asking)
        {
            return kept;
        }

        var ask = kept.Value;
        // the key holds the time of the ask, so an agent's retries write one event
        var key = string.Create(CultureInfo.InvariantCulture, $"{ask.Launch.Value}:{ask.AskedAt.ToUnixTimeMilliseconds()}");
        return await log.Append(EventTypes.QuotaAlert, new QuotaAlerted(ask.Launch, ask.NeededMicroUsd, ask.ExpiresAt), key,
            cancellationToken).ConfigureAwait(false) is { } refused
            ? refused
            : ask;
    }
}
