using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>
/// The 'home-decisions' collector (issue 5250): each minute it reads every decision source, makes one Home row per decision whatever the number of surfaces that
/// report it, and writes what <see cref="HomeDecisionReconcile"/> plans: an answered decision becomes done for every surface, a materially changed one opens again.
/// A source that can't be read is noted on the <see cref="HomeSourceBoard"/> and its decisions stay. While the views rebuild the pass writes nothing, since both the
/// held rows and the view-backed sources are half read then.
/// </summary>
/// <param name="sources">The decision sources, in the order their words win.</param>
/// <param name="view">The Home rows this collector raised before.</param>
/// <param name="views">The board cards and session links a decision's card is found by.</param>
/// <param name="status">Whether the views are whole.</param>
/// <param name="board">Where each source's read is noted.</param>
/// <param name="writer">Appends the pass's events.</param>
/// <param name="clock">The read time.</param>
internal sealed class HomeDecisionsService(IEnumerable<IHomeDecisionSource> sources, IHomeViewReader view, IViewReader views,
    IProjectorStatus status, HomeSourceBoard board, HomeDecisionWriter writer, TimeProvider clock)
    : IScheduledService
{
    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Puts each decision that waits on the owner on Home once, whatever the number of places that ask for it, and takes it off when it is answered.";

    private static readonly HashSet<HomeKind> _kinds = [.. Enum.GetValues<HomeKind>()];

    internal static ServiceName ServiceId { get; } = ServiceName.From(HomeDecisionReconcile.SourceName);

    /// <summary>Runs without a profile entry, every minute.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromMinutes(1)), Description);

    public ServiceName Identity() => ServiceId;

    public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var current = status.Current;
        if (current.Rebuilding || current.Stalled || current.Starting)
        {
            return new ScheduledResult(Idle: true, "ok: the views are not whole, nothing read");
        }

        var held = await HomeHeldRows.Of(view, HomeDecisionReconcile.SourceName, _kinds, cancellationToken).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        var now = clock.GetUtcNow();
        var (reads, sightings) = await ReadSources(held.Value, now, cancellationToken).ConfigureAwait(false);
        var plan = HomeDecisionReconcile.Plan(await WithCards(sightings, cancellationToken).ConfigureAwait(false), reads, held.Value, now);
        var down = reads.Count(static r => r is { Ok: false, NotSetUp: false });   // why: a source that is not set up has nothing to read
        if (plan.IsEmpty)
        {
            return down == 0 ? ScheduledResult.Quiet : new ScheduledResult(Idle: true, string.Create(CultureInfo.InvariantCulture, $"ok: {down} source(s) not read, their rows kept"));
        }

        var written = await writer.Write(plan, run, cancellationToken).ConfigureAwait(false);
        if (written.IsError)
        {
            return written.Error;
        }

        var changes = string.Create(CultureInfo.InvariantCulture,
            $"ok: {plan.Raised.Count} raised, {plan.Settled.Count} answered, {plan.Reopened.Count} reopened, {plan.Cleared.Count} cleared");
        return new ScheduledResult(Idle: false, string.Create(CultureInfo.InvariantCulture, $"{changes}, {down} source(s) not read"));
    }

    // Every source's read and, of the good ones, what they report, in source order. Each source gets the open decisions it reported before, so it can say which are answered.
    private async ValueTask<(List<HomeSourceRead> Reads, List<HomeSighting> Sightings)> ReadSources(IReadOnlyList<HomeRow> held, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var reads = new List<HomeSourceRead>();
        var sightings = new List<HomeSighting>();
        foreach (var source in sources)
        {
            var result = await source.Read([.. held.Where(r => Open(r, source.Name))], now, cancellationToken).ConfigureAwait(false);
            board.Record(result.Read);
            reads.Add(result.Read);
            sightings.AddRange(result.Read.Ok ? result.Sightings : []);
        }

        return (reads, sightings);
    }

    private static bool Open(HomeRow row, string source) =>
        row is { State: not HomeState.Done, Decision: { AnsweredOn: null } decision } && decision.Surfaces.Any(s => string.Equals(s.Source, source, StringComparison.Ordinal));

    // The one seam where a decision gets its board card (issue 5250): a sighting that names a pull request, a session or an issue is matched against what the boards store.
    private async ValueTask<IReadOnlyList<HomeSighting>> WithCards(List<HomeSighting> sightings, CancellationToken cancellationToken)
    {
        if (!sightings.Exists(static s => s.Card is null && s.CardHint is not null))
        {
            return sightings;
        }

        var cards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        var links = await views.List<SessionLinkRow>(ViewNames.SessionLinks, cancellationToken).ConfigureAwait(false);
        if (cards.IsError || links.IsError)
        {
            return sightings;   // why: a row keeps the card it had; a board that can't be read links nothing new
        }

        IReadOnlyList<HomeCardFact> facts =
        [
            .. cards.Value.Select(static c => new HomeCardFact(c.Id.Value, c.PrimaryPr, c.IssueKey)),
            .. links.Value.Where(static l => l.Card.HasValue).Select(static l => new HomeCardFact(l.Card.GetValueOrDefault().Value, PrimaryPr: null, IssueKey: null, l.Session.Value)),
        ];
        return [.. sightings.Select(s => s.Card is null && s.CardHint is not null ? s with { Card = HomeCardLink.Resolve(s.CardHint, facts) } : s)];
    }
}
