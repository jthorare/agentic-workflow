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
    public ValueTask<Result<string?>> Of(LaunchId launch, CancellationToken cancellationToken) =>
        LaunchEfforts.Read(ledger, events, launch, cancellationToken);
}
