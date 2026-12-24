using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Digests;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.GetDigest;

/// <summary>Reads the newest delivered digest from the ledger. It stays readable after the digest is turned off. A session sees its own repo's lines and the count of the rest.</summary>
/// <param name="profiles">The live profile, for the 'digest:' block.</param>
/// <param name="ledger">Holds the delivered digests.</param>
/// <param name="events">Reads the payload.</param>
/// <param name="callers">The caller; a read needs one.</param>
/// <param name="clock">The time, and the machine's timezone.</param>
internal sealed class GetDigestService(IApprovedProfile profiles, ILedgerReader ledger, EventFactory events, ICallerContextAccessor callers, TimeProvider clock) : IService<GetDigestRequest, GetDigestResponse>
{
    public async ValueTask<Result<GetDigestResponse>> Handle(GetDigestRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("the digest needs a caller");
        }

        var live = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        if (live.IsError)
        {
            return live.Error;
        }

        var latest = await Latest(caller, cancellationToken).ConfigureAwait(false);
        if (latest.IsError)
        {
            return latest.Error;
        }

        if (live.Value?.Profile.Digest is not { } settings || !DigestSettings.IsOn(settings))
        {
            return new GetDigestResponse(Enabled: false, Timezone: null, NextDue: null, latest.Value);
        }

        var schedule = DigestSchedule.From(settings.Timezone, settings.At, settings.QuietHours, DigestSchedule.MachineZone(clock));
        return schedule.IsError ? schedule.Error : new GetDigestResponse(Enabled: true, schedule.Value.Timezone, schedule.Value.Next(clock.GetUtcNow()), latest.Value);
    }

    private async ValueTask<Result<DigestView?>> Latest(CallerContext caller, CancellationToken cancellationToken)
    {
        var found = await ledger.Latest(EventTypes.DigestDelivered, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { } recorded)
        {
            return Results.Success<DigestView?>(value: null);
        }

        var read = events.Payload<DigestRecord>(recorded);
        return read.IsError ? read.Error : Results.Success(read.Value.Digest is { } digest ? View(read.Value, digest, caller) : null);
    }

    private static DigestView View(DigestRecord record, DailyDigest digest, CallerContext caller)
    {
        if (caller.Class != CallerClass.Session)
        {
            return new DigestView(record.Due, record.At, record.Since, digest.Groups, digest.Omitted);
        }

        DigestGroup[] seen = [.. digest.Groups.Select(g => new DigestGroup(g.Project, Own(g.Decisions, caller), Own(g.Failures, caller), Own(g.Recoveries, caller))).Where(static g => Count(g) > 0)];
        return new DigestView(record.Due, record.At, record.Since, seen, digest.Omitted + digest.Groups.Sum(Count) - seen.Sum(Count));
    }

    // why: a session with no repo sees nothing, so a line with no repo never matches it (null is not its repo)
    private static IReadOnlyList<DigestEntry> Own(IReadOnlyList<DigestEntry> lines, CallerContext caller) => [.. lines.Where(l => l.Repo is { } repo && repo == caller.Repo)];

    private static int Count(DigestGroup group) => group.Decisions.Count + group.Failures.Count + group.Recoveries.Count;
}
