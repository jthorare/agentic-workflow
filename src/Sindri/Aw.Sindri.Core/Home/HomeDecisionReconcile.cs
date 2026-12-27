using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Home;

/// <summary>
/// The rule the decisions collector writes by (issue 5250). Sightings with one key (<see cref="HomeDecisionIdentity"/>) are one row that lists every surface.
/// <list type="bullet">
/// <item><description>One surface that says the decision is answered (<see cref="HomeSighting.Answered"/>) takes it off Home for every surface.</description></item>
/// <item><description>A surface that only stops reporting it, with its source read, leaves the row's list of surfaces. The row stays while another surface asks and is cleared when none is left.</description></item>
/// <item><description>A source that was not read keeps its surfaces and facts: its silence changes nothing. One that read only a part (<see cref="HomeSourceRead.KeyPrefix"/>) counts as not read for every other key.</description></item>
/// <item><description>A surface that comes back while the row is open joins it again. An answered decision opens again only when a surface asks with a materially changed fact (<see cref="HomeDecisionFacts"/>).</description></item>
/// <item><description>A row with no repo takes the first one a surface knows; a repo, once set, never changes.</description></item>
/// <item><description>A snoozed decision opens again when its time comes, or earlier when the ask moved (issue 5251).</description></item>
/// </list>
/// An answered row is kept for <see cref="AnsweredKeep"/> after the last surface left, so a surface that comes back with the old facts raises nothing.
/// A surface of an aw-meta team that is no longer the one read counts as left.
/// </summary>
public static class HomeDecisionReconcile
{
    /// <summary>The source name of every decision row.</summary>
    public const string SourceName = "home-decisions";

    /// <summary>How long an answered decision is remembered once no surface asks for it.</summary>
    public static TimeSpan AnsweredKeep { get; } = TimeSpan.FromDays(30);

    /// <summary>The plan for one pass.</summary>
    /// <param name="sightings">What the sources that were read report now, in source order; the first sighting of a key words its row.</param>
    /// <param name="reads">How each source's read went. A source not listed counts as read.</param>
    /// <param name="held">The decision rows Home holds, in any state.</param>
    /// <param name="now">When the pass read the sources.</param>
    /// <returns>The plan; empty when nothing moved.</returns>
    public static HomePlan Plan(IReadOnlyList<HomeSighting> sightings, IReadOnlyList<HomeSourceRead> reads, IReadOnlyList<HomeRow> held, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(sightings);
        ArgumentNullException.ThrowIfNull(reads);
        ArgumentNullException.ThrowIfNull(held);
        var down = reads.Where(static r => !r.Ok).Select(static r => r.Name).ToHashSet(StringComparer.Ordinal);
        var seen = sightings.Where(s => !down.Contains(s.Surface.Source)).ToLookup(static s => s.Key, StringComparer.Ordinal);
        var pass = new Pass(now);
        var heldKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in held)
        {
            if (row.Decision is { } before && heldKeys.Add(before.Key))
            {
                pass.Held(row, before, HomeDecisionRead.Of(before, [.. seen[before.Key]], Unread(before.Key, reads)), OtherTeam(before.Key, reads));
            }
        }

        foreach (var found in seen.Where(g => !heldKeys.Contains(g.Key)))
        {
            pass.New(found.Key, HomeDecisionRead.Of(before: null, [.. found], down));
        }

        return pass.Plan();
    }

    // The sources that say nothing of a decision by their silence: not read at all, or read only for other keys.
    private static HashSet<string> Unread(string key, IReadOnlyList<HomeSourceRead> reads) =>
        reads.Where(r => !r.Ok || (r.KeyPrefix is { } prefix && !key.StartsWith(prefix, StringComparison.Ordinal))).Select(static r => r.Name).ToHashSet(StringComparer.Ordinal);

    // The sources that now read another aw-meta team than the key's: they will not speak of it again.
    private static HashSet<string> OtherTeam(string key, IReadOnlyList<HomeSourceRead> reads) =>
        HomeDecisionIdentity.MetaTeamOf(key) is { } team
            ? reads.Where(r => r.Ok && r.KeyPrefix is { } prefix && !prefix.StartsWith(HomeDecisionIdentity.MetaTeam(team), StringComparison.Ordinal)).Select(static r => r.Name).ToHashSet(StringComparer.Ordinal)
            : [];

    // One pass's working lists.
    private sealed class Pass(DateTimeOffset now)
    {
        private readonly List<HomeRaise> _raised = [];
        private readonly List<HomeRaise> _changed = [];
        private readonly List<HomeRowId> _cleared = [];
        private readonly List<HomeSettle> _settled = [];
        private readonly List<HomeSettle> _reopened = [];
        private readonly List<HomeSettle> _woke = [];

        internal HomePlan Plan() => new(_raised, _changed, _cleared) { Settled = _settled, Reopened = _reopened, Woke = _woke };

        // A decision Home does not hold: raised, unless no surface asks, one already says it is answered, or its key can't be a row id.
        internal void New(string key, HomeDecisionRead read)
        {
            if (read.Asks.Count == 0 || read.AnsweredOn is not null || !HomeDecisionIdentity.TryRowId(key, out var id))
            {
                return;
            }

            var lead = read.Asks[0];
            var blank = new HomeDecision(key, string.Empty, HomeDecisionFacts.None, [], [], lead.Urgency, lead.NextAction);
            _raised.Add(new HomeRaise(lead.Row with
            {
                Id = id,
                Version = 1,
                State = HomeState.Open,
                SnoozeUntil = null,
                DoneAt = null,
                Since = read.Asks.Min(static s => s.Row.Since),
                Links = Links(read.Asks),
                Source = new HomeSource(SourceName, now, Connection: null),
                Repo = RepoOf(read),
                Decision = Merged(blank, read),
            }, Edges: []));
        }

        // A decision Home holds, with what the read sources say of it now.
        internal void Held(HomeRow current, HomeDecision before, HomeDecisionRead read, HashSet<string> otherTeam)
        {
            var muted = current.State == HomeState.Muted;   // why: a muted row is the owner's; an answer neither marks it done nor opens it
            if (!muted && (current.State == HomeState.Done || before.AnsweredOn is not null))
            {
                Closed(current, before, read, Forgotten(current, read, otherTeam));
            }
            else if (!muted && read.AnsweredOn is { } source)
            {
                Answer(current, before, read, source);
            }
            else if (read.Surfaces.Count == 0)
            {
                _cleared.Add(current.Id);
            }
            else
            {
                Change(Awake(current, read), before, read);
            }
        }

        // why: a snoozed decision wakes when its time came, or at once when the ask itself moved, since the owner put off another question (issue 5251); a due row wakes even while its source can't be read
        private HomeRow Awake(HomeRow current, HomeDecisionRead read)
        {
            if (current.State != HomeState.Snoozed || (current.SnoozeUntil > now && !read.News))
            {
                return current;
            }

            var awake = current with { Version = current.Version + 1, State = HomeState.Open, SnoozeUntil = null };
            _woke.Add(new HomeSettle(awake.Id, awake.Version, now));
            return awake;
        }

        // A decision that is still asked for: written only when something moved.
        private void Change(HomeRow current, HomeDecision before, HomeDecisionRead read)
        {
            var next = Next(current, read, Merged(before, read));
            if (Moved(current, next))
            {
                _changed.Add(new HomeRaise(next, Edges: []));
            }
        }

        // why: the change goes first and carries who answered; when the pass ends between the two events, the next one sees an open row with an answer and only settles it
        private void Answer(HomeRow current, HomeDecision before, HomeDecisionRead read, string source)
        {
            var decision = Merged(before, read) with { AnsweredOn = source, Surfaces = HomeDecisionRead.Ordered([.. before.Surfaces, .. read.Surfaces]) };
            var next = Next(current, read, decision);
            _changed.Add(new HomeRaise(next, Edges: []));
            _settled.Add(new HomeSettle(current.Id, next.Version + 1, now));
        }

        // An answered decision, or one the owner marked done: open again only for a materially changed ask.
        private void Closed(HomeRow current, HomeDecision before, HomeDecisionRead read, bool forgotten)
        {
            var done = current.State == HomeState.Done;
            if (read is { News: true, AnsweredOn: null })
            {
                Reopen(current, done, read, Merged(before, read));
            }
            else if (!done)
            {
                _settled.Add(new HomeSettle(current.Id, current.Version + 1, now));
            }
            else if (forgotten)
            {
                _cleared.Add(current.Id);
            }
            else if (!before.Seen.SequenceEqual(read.Seen, StringComparer.Ordinal))
            {
                // why: only the facts are kept current, so a surface that reaches an already answered state later doesn't look new; the words and surfaces stay as they were answered
                _changed.Add(new HomeRaise(current with { Version = current.Version + 1, Decision = before with { Facts = read.Facts, Digest = read.Facts.Digest(), Seen = read.Seen } }, Edges: []));
            }
        }

        // no surface asks, none is left but those that can't speak of it again, and it was answered long enough ago
        private bool Forgotten(HomeRow current, HomeDecisionRead read, HashSet<string> otherTeam) =>
            read.Asks.Count == 0 && read.Surfaces.All(s => otherTeam.Contains(s.Source)) && now - (current.DoneAt ?? now) > AnsweredKeep;

        // why: the revive goes first; when the pass ends before the change, the next one still sees the fact as new and writes the change
        private void Reopen(HomeRow current, bool done, HomeDecisionRead read, HomeDecision decision)
        {
            var open = done ? current with { Version = current.Version + 1 } : current;
            if (done)
            {
                _reopened.Add(new HomeSettle(open.Id, open.Version, now));
            }

            // why: it is asked anew, so it has waited since this ask and not since the first one
            var next = Next(open, read, decision) with { Since = read.Asks.Min(static s => s.Row.Since) };
            _changed.Add(new HomeRaise(next, Edges: []) { Restarted = true });
        }

        // The held row at its next version, in the words of the first surface that asks. A repo that was not known is filled in; a known one stays, since it decides which sessions read the row.
        private static HomeRow Next(HomeRow current, HomeDecisionRead read, HomeDecision decision)
        {
            var next = current with { Version = current.Version + 1, Decision = decision, Repo = current.Repo ?? RepoOf(read) };
            if (read.KeepWords || read.Asks.Count == 0)
            {
                return next;
            }

            var lead = read.Asks[0].Row;
            return next with
            {
                Title = lead.Title,
                Facts = lead.Facts,
                WaitsOn = lead.WaitsOn,
                Links = Links(read.Asks),
                Actions = lead.Actions,
            };
        }

        // The open decision after this pass: the read's facts and surfaces, and the words of the surfaces that ask.
        private static HomeDecision Merged(HomeDecision before, HomeDecisionRead read)
        {
            var merged = before with
            {
                Digest = read.Facts.Digest(),
                Facts = read.Facts,
                Surfaces = read.Surfaces,
                Seen = read.Seen,
                Project = read.Asks.Select(static s => s.Project).FirstOrDefault(static p => p is not null) ?? before.Project,
                Card = read.Asks.Select(static s => s.Card).FirstOrDefault(static c => c is not null) ?? before.Card,
                AnsweredOn = null,
            };
            return read.KeepWords || read.Asks.Count == 0
                ? merged
                : merged with { Urgency = read.Asks.Min(static s => s.Urgency), NextAction = read.Asks[0].NextAction };
        }

        // The first repo a surface that asks knows.
        private static RepoName? RepoOf(HomeDecisionRead read) => read.Asks.Select(static s => s.Row.Repo).FirstOrDefault(static r => r is not null);

        private static IReadOnlyList<HomeLink> Links(IReadOnlyList<HomeSighting> asks) => [.. asks.SelectMany(static s => s.Row.Links).Distinct()];

        // why: the same test as HomeReconcile (why chip, waits-on, actions, links), plus the repo and the decision record; a title or an age alone writes nothing
        private static bool Moved(HomeRow current, HomeRow next) =>
            !string.Equals(Why(current), Why(next), StringComparison.Ordinal)
            || !string.Equals(current.WaitsOn, next.WaitsOn, StringComparison.Ordinal)
            || !current.Actions.SequenceEqual(next.Actions, StringComparer.Ordinal)
            || !current.Links.SequenceEqual(next.Links)
            || !Nullable.Equals(current.Repo, next.Repo)
            || !next.Decision!.Same(current.Decision);   // why: Next always sets the decision

        private static string? Why(HomeRow row) => row.Facts.FirstOrDefault(static f => f.Kind == HomeFactKind.Why)?.Text;
    }
}
