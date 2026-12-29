using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Core.Launches;

/// <summary><see cref="ILaunchEfforts"/> over the ledger's idempotency-key index: reads 'launch.started', then 'item.open-requested'.</summary>
/// <param name="ledger">The ledger, read-only.</param>
/// <param name="events">Reads the event payloads.</param>
internal sealed class LedgerLaunchEfforts(ILedgerReader ledger, EventFactory events) : ILaunchEfforts
{
    public async ValueTask<Result<string?>> Of(LaunchId launch, CancellationToken cancellationToken)
    {
        var outcome = await ledger.ByKey($"launch.outcome:{launch.Value}", cancellationToken).ConfigureAwait(false);
        if (outcome.IsError)
        {
            return outcome.Error;
        }

        if (outcome.Value is { } started && string.Equals(started.Envelope.Type, EventTypes.LaunchStarted, StringComparison.Ordinal))
        {
            var payload = events.Payload<LaunchStarted>(started);
            return payload.IsError ? payload.Error : Results.Success(payload.Value.Effort);
        }

        var asked = await ledger.ByKey($"{EventTypes.ItemOpenRequested}:{launch.Value}", cancellationToken).ConfigureAwait(false);
        if (asked.IsError || asked.Value is null)
        {
            return asked.IsError ? asked.Error : Results.Success<string?>(value: null);
        }

        var request = events.Payload<ItemOpenRequested>(asked.Value);
        return request.IsError ? request.Error : Results.Success(request.Value.Effort);
    }
}
