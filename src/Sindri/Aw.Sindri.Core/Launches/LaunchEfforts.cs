using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Core.Launches;

/// <summary>Reads a launch's recorded effort from the ledger's idempotency-key index (issue 5696): 'launch.started', then 'item.open-requested'.</summary>
public static class LaunchEfforts
{
    /// <summary>The effort recorded for <paramref name="launch"/>, or null when none was chosen.</summary>
    /// <param name="ledger">The ledger, read-only.</param>
    /// <param name="events">Reads the event payloads.</param>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The effort level, or null.</returns>
    public static ValueTask<Result<string?>> Read(ILedgerReader ledger, EventFactory events, LaunchId launch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        return Read(ledger.ByKey, events, launch, cancellationToken);
    }

    /// <summary>The effort recorded for <paramref name="launch"/>, or null when none was chosen.</summary>
    /// <param name="ledger">The ledger store.</param>
    /// <param name="events">Reads the event payloads.</param>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The effort level, or null.</returns>
    public static ValueTask<Result<string?>> Read(ILedgerStore ledger, EventFactory events, LaunchId launch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        return Read(ledger.ByKey, events, launch, cancellationToken);
    }

    private static async ValueTask<Result<string?>> Read(Func<string, CancellationToken, ValueTask<Result<LedgerEvent?>>> byKey, EventFactory events, LaunchId launch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(events);
        var outcome = await byKey($"launch.outcome:{launch.Value}", cancellationToken).ConfigureAwait(false);
        if (outcome.IsError)
        {
            return outcome.Error;
        }

        if (outcome.Value is { } started && string.Equals(started.Envelope.Type, EventTypes.LaunchStarted, StringComparison.Ordinal))
        {
            var payload = events.Payload<LaunchStarted>(started);
            return payload.IsError ? payload.Error : Results.Success(payload.Value.Effort);
        }

        var asked = await byKey($"{EventTypes.ItemOpenRequested}:{launch.Value}", cancellationToken).ConfigureAwait(false);
        if (asked.IsError || asked.Value is null)
        {
            return asked.IsError ? asked.Error : Results.Success<string?>(value: null);
        }

        var request = events.Payload<ItemOpenRequested>(asked.Value);
        return request.IsError ? request.Error : Results.Success(request.Value.Effort);
    }
}
