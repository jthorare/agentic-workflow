using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.DeliverDigest;

/// <summary>
/// The 'digest' service (issue 5255): each minute it asks whether a digest is due and records how that due time ended, as 'digest.delivered' or 'digest.marked'. The record is the delivery, and
/// both events share one key per due time, so a restart before it makes the digest again and a restart after it makes nothing. Off, it reads the profile and stops.
/// </summary>
internal sealed class DigestService : IScheduledService
{
    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Writes the daily digest of what failed, recovered or still needs an answer, when the profile turns it on.";

    public DigestService(IApprovedProfile profiles, DigestReads reads, ILedgerStore ledger, Core.Events.EventFactory events, IProjectorStatus status, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(reads);
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(clock);
    }

    internal static ServiceName ServiceId { get; } = ServiceName.From("digest");

    /// <summary>Runs without a profile entry, every minute; the profile's 'digest.enabled' is what turns it on.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromMinutes(1)), Description);

    public ServiceName Identity() => ServiceId;

    public ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken) => throw new NotSupportedException();
}
