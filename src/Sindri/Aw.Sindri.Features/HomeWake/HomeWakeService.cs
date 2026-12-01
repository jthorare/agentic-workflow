using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Scheduling;

namespace Aw.Sindri.Features.HomeWake;

/// <summary>
/// The 'home-wake' sweep (home spec §5.3, #3030): each minute it reads the snoozed rows. A row whose source answered after the snooze began, and that was snoozed
/// 'unless replied', is cleared (<see cref="HomeRevive"/> decides; its collector raises it again as open). A row whose time has come wakes. Either happens once:
/// the next read finds the row open or gone, and the event keys repeat for a replayed slot.
/// </summary>
/// <param name="view">The Home view.</param>
/// <param name="activity">What each snoozed row's source shows now.</param>
/// <param name="writer">Appends the pass's events.</param>
/// <param name="clock">The clock.</param>
internal sealed class HomeWakeService(IHomeViewReader view, IHomeActivityReader activity, HomeRowWriter writer, TimeProvider clock) : IScheduledService
{
    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Wakes snoozed Home rows when their time comes, and clears an 'unless replied' row once its source answers.";

    // why: the view pages at 200 rows; the walk is capped instead of trusted to end (as HomeHeldRows does)
    private const int MaxPages = 50;

    private static readonly HomeState[] _snoozed = [HomeState.Snoozed];

    internal static ServiceName ServiceId { get; } = ServiceName.From("home-wake");

    /// <summary>Runs without a profile entry, every minute.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromMinutes(1)), Description);

    public ServiceName Identity() => ServiceId;

    public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var rows = await Snoozed(cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var now = clock.GetUtcNow();
        var cleared = new List<HomeRowId>();
        var woken = new List<HomeWaking>();
        foreach (var row in rows.Value)
        {
            var answered = await Answered(row, cancellationToken).ConfigureAwait(false);
            if (answered.IsError)
            {
                return answered.Error;
            }

            if (answered.Value)
            {
                cleared.Add(row.Id);
            }
            else if (row.SnoozeUntil is { } until && until <= now)
            {
                woken.Add(new HomeWaking(row.Id, row.Version + 1));
            }
        }

        if (cleared.Count == 0 && woken.Count == 0)
        {
            return ScheduledResult.Quiet;
        }

        var wrote = await writer.Wake(woken, run, cancellationToken).ConfigureAwait(false);
        if (wrote.IsError)
        {
            return wrote.Error;
        }

        var plan = new HomePlan(Raised: [], Changed: [], cleared, Revived: []);
        var clearedWritten = cleared.Count == 0 ? Results.Success(0) : await writer.Write(plan, run, cancellationToken).ConfigureAwait(false);
        return clearedWritten.IsError
            ? clearedWritten.Error
            : new ScheduledResult(Idle: false, string.Create(CultureInfo.InvariantCulture, $"ok: {woken.Count} woke, {cleared.Count} cleared on a reply"));
    }

    // True when the row was snoozed 'unless replied' and its source answered after the snooze began (the revive rule, with the snooze start as the mark).
    private async ValueTask<Result<bool>> Answered(HomeRow row, CancellationToken cancellationToken)
    {
        if (!row.SnoozeUnlessReplied || row.SnoozedAt is not { } since)
        {
            return false;
        }

        var seen = await activity.Latest(row, cancellationToken).ConfigureAwait(false);
        return seen.IsError ? seen.Error : HomeRevive.Decide(since, doneHeadSha: null, seen.Value).Revive;
    }

    private async ValueTask<Result<IReadOnlyList<HomeRow>>> Snoozed(CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, HomeRow>(StringComparer.Ordinal);
        string? after = null;
        for (var page = 0; page < MaxPages; page++)
        {
            var read = await view.List(new HomeQuery(Group: null, _snoozed, after, HomePaging.MaxLimit), cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            foreach (var row in read.Value.Rows.Where(static r => r.State == HomeState.Snoozed))
            {
                found[row.Id.Value] = row;
            }

            if (read.Value.Cursor is not { } next)
            {
                break;
            }

            after = next;
        }

        return Results.Success<IReadOnlyList<HomeRow>>([.. found.Values]);
    }
}
