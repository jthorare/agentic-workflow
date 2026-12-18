using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.DigestPlans;
using Aw.Sindri.Core.Digests;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.DeliverDigest;

/// <summary>
/// The 'digest' service (issue 5255): each minute it asks whether a digest is due and records how that due time ended, as 'digest.delivered' or 'digest.marked'. The record is the delivery, and
/// both events share one key per due time, so a restart before it makes the digest again and a restart after it makes nothing. Off, it reads the profile and stops.
/// It only adds a summary: the rows a failure, a question or an approval raises are there before it and never wait for it.
/// </summary>
/// <param name="profiles">The live profile, for the 'digest:' block.</param>
/// <param name="reads">What a digest is made from.</param>
/// <param name="ledger">Records it.</param>
/// <param name="events">Builds the entry.</param>
/// <param name="status">Whether the views are whole, and how far they are.</param>
/// <param name="clock">The time, and the machine's timezone.</param>
internal sealed class DigestService(IApprovedProfile profiles, DigestReads reads, ILedgerStore ledger, EventFactory events, IProjectorStatus status, TimeProvider clock) : IScheduledService
{
    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Writes the daily digest of what failed, recovered or still needs an answer, when the profile turns it on.";

    internal static ServiceName ServiceId { get; } = ServiceName.From("digest");

    /// <summary>Runs without a profile entry, every minute; the profile's 'digest.enabled' is what turns it on.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromMinutes(1)), Description);

    public ServiceName Identity() => ServiceId;

    public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var live = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        if (live.IsError || live.Value?.Profile.Digest is not { } settings || !DigestSettings.IsOn(settings))
        {
            return ScheduledResult.Quiet;   // why: a profile that can't be read has its own check and message; this service must not add a second failure for it
        }

        var current = status.Current;
        if (current.Rebuilding || current.Stalled || current.Starting)
        {
            return new ScheduledResult(Idle: true, "ok: the views are not whole, the digest waits");
        }

        var schedule = DigestSchedule.From(settings.Timezone, settings.At, settings.QuietHours, DigestSchedule.MachineZone(clock));
        if (schedule.IsError)
        {
            return schedule.Error;
        }

        var last = await reads.Last(cancellationToken).ConfigureAwait(false);
        return last.IsError ? last.Error : await Settle(run, schedule.Value, last.Value, current.Cursor, cancellationToken).ConfigureAwait(false);
    }

    // The due time that passed, if any, and its record. The first pass after the digest is turned on only marks where it starts.
    private async ValueTask<Result<ScheduledResult>> Settle(ScheduledRun run, DigestSchedule schedule, DigestRecord? last, long cursor, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if ((last is null ? now : schedule.Due(last.Due, now)) is not { } due)
        {
            return ScheduledResult.Quiet;
        }

        var open = await reads.Open(cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        var moment = new DigestMoment(due, now, cursor, schedule.Timezone);
        if (last is null)
        {
            return await Append(run, DigestPlan.Opened(moment, open.Value), "ok: the digest is on, the first one comes at the next delivery time", cancellationToken).ConfigureAwait(false);
        }

        var runs = await reads.Runs(last, cursor, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return runs.Error;
        }

        var record = DigestPlan.At(last, moment, runs.Value, open.Value);
        return await Append(run, record, record.Digest is { } digest ? Summary(digest) : "ok: nothing new, no digest", cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ScheduledResult>> Append(ScheduledRun run, DigestRecord record, string summary, CancellationToken cancellationToken)
    {
        var entry = events.Entry(record.Digest is null ? EventTypes.DigestMarked : EventTypes.DigestDelivered, record, record.Key());
        var appended = await ledger.Append(entry, run.Grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : appended.Value.AlreadyRecorded ? ScheduledResult.Quiet : new ScheduledResult(Idle: false, summary);
    }

    private static string Summary(DailyDigest digest) => string.Create(CultureInfo.InvariantCulture,
        $"ok: {digest.Groups.Sum(static g => g.Decisions.Count)} decision(s), {digest.Groups.Sum(static g => g.Failures.Count)} failure(s), {digest.Groups.Sum(static g => g.Recoveries.Count)} recovered");
}
