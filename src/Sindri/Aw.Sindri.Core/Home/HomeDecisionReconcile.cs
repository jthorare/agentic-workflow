using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Home;

/// <summary>
/// The rule the decisions collector writes by (issue 5250). Sightings with one key (<see cref="HomeDecisionIdentity"/>) are one row that lists every surface.
/// A decision leaves Home for every surface when one surface says it is answered, or stops reporting it while its source was read. It comes back only when its
/// facts digest moved (<see cref="HomeDecisionFacts"/>) and a surface still reports it open. A source that was not read keeps its surfaces: its silence clears nothing.
/// </summary>
public static class HomeDecisionReconcile
{
    /// <summary>The source name of every decision row.</summary>
    public const string SourceName = "home-decisions";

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
        var seen = sightings.Where(s => !down.Contains(s.Surface.Source)).GroupBy(static s => s.Key, StringComparer.Ordinal).ToDictionary(static g => g.Key, static g => g.ToList(), StringComparer.Ordinal);
        var heldByKey = new Dictionary<string, HomeRow>(StringComparer.Ordinal);
        foreach (var row in held.Where(static r => r.Decision is not null))
        {
            heldByKey[row.Decision!.Key] = row;   // why: the Where keeps only rows with a decision
        }

        var pass = new Pass(down, now);
        foreach (var (key, list) in seen)
        {
            if (heldByKey.TryGetValue(key, out var current))
            {
                pass.Held(current, list);
            }
            else
            {
                pass.New(key, list);
            }
        }

        foreach (var (key, current) in heldByKey.Where(h => !seen.ContainsKey(h.Key)))
        {
            pass.Held(current, []);
        }

        return pass.Plan();
    }

    private static IReadOnlyList<HomeSurface> Ordered(IEnumerable<HomeSurface> surfaces) =>
        [.. surfaces.Distinct().OrderBy(static s => s.Source, StringComparer.Ordinal).ThenBy(static s => s.Ref, StringComparer.Ordinal)];

    private static HomeDecisionFacts Facts(IReadOnlyList<HomeSighting> seen, HomeDecisionFacts? heldFacts) =>
        seen.Aggregate(HomeDecisionFacts.None, static (facts, s) => facts.Over(s.Facts)).Over(heldFacts);

    // One pass's working lists.
    private sealed class Pass(HashSet<string> down, DateTimeOffset now)
    {
        private readonly List<HomeRaise> _raised = [];
        private readonly List<HomeRaise> _changed = [];
        private readonly List<HomeRowId> _cleared = [];
        private readonly List<HomeSettle> _settled = [];
        private readonly List<HomeSettle> _reopened = [];

        internal HomePlan Plan() => new(_raised, _changed, _cleared) { Settled = _settled, Reopened = _reopened };

        // A decision Home does not hold: raised, unless a surface already says it is answered or its key can't be a row id.
        internal void New(string key, List<HomeSighting> seen)
        {
            if (seen.Exists(static s => s.Answered) || !HomeDecisionIdentity.TryRowId(key, out var id))
            {
                return;
            }

            var lead = seen[0];
            var facts = Facts(seen, heldFacts: null);
            var decision = Decision(key, facts, Ordered(seen.Select(static s => s.Surface)), seen, held: null, answeredOn: null);
            _raised.Add(new HomeRaise(lead.Row with
            {
                Id = id,
                Version = 1,
                State = HomeState.Open,
                SnoozeUntil = null,
                DoneAt = null,
                Since = seen.Min(static s => s.Row.Since),
                Links = Links(seen),
                Source = new HomeSource(SourceName, now, Connection: null),
                Decision = decision,
            }, Edges: []));
        }

        // A decision Home holds, with what the read sources say of it now (nothing, when none reports it).
        internal void Held(HomeRow current, List<HomeSighting> seen)
        {
            var before = current.Decision!;   // why: the caller passes only rows with a decision
            var kept = before.Surfaces.Where(s => down.Contains(s.Source)).ToList();
            var surfaces = Ordered([.. seen.Select(static s => s.Surface), .. kept]);
            if (surfaces.Count == 0)
            {
                _cleared.Add(current.Id);
                return;
            }

            var read = new Read(seen, surfaces, Facts(seen, before.Facts), seen.Find(static s => s.Answered)?.Surface.Source, KeepWords: kept.Count > 0);
            if (before.AnsweredOn is null)
            {
                StillOpen(current, before, read);
            }
            else
            {
                Answered(current, before, read);
            }
        }

        // An open decision: answered when a surface says so or one that held it stopped reporting it while its source was read; else changed when something moved.
        private void StillOpen(HomeRow current, HomeDecision before, Read read)
        {
            var dropped = before.Surfaces.FirstOrDefault(s => !down.Contains(s.Source) && !read.Seen.Exists(x => x.Surface == s))?.Source;
            var answeredOn = read.Explicitly ?? dropped;
            var next = Next(current, read, Decision(before.Key, read.Facts, read.Surfaces, read.Seen, before, answeredOn));
            if (answeredOn is not null)
            {
                _changed.Add(new HomeRaise(next, Edges: []));
                _settled.Add(new HomeSettle(current.Id, next.Version + 1, now));
            }
            else if (Moved(current, next))
            {
                _changed.Add(new HomeRaise(next, Edges: []));
            }
        }

        // An answered decision: open again only when its facts digest moved and a surface reports it open; else only its list of surfaces is kept current.
        private void Answered(HomeRow current, HomeDecision before, Read read)
        {
            var reopen = read.Explicitly is null && read.Seen.Count > 0 && !string.Equals(read.Facts.Digest(), before.Digest, StringComparison.Ordinal);
            if (reopen)
            {
                var next = Next(current, read, Decision(before.Key, read.Facts, read.Surfaces, read.Seen, before, answeredOn: null));
                _changed.Add(new HomeRaise(next, Edges: []));
                _reopened.Add(new HomeSettle(current.Id, next.Version + 1, now));
            }
            else if (!before.Surfaces.SequenceEqual(read.Surfaces))
            {
                // why: an answered row keeps its words and facts, so the last surface leaving still clears it and a replay changes nothing the owner sees
                _changed.Add(new HomeRaise(current with { Version = current.Version + 1, Decision = before with { Surfaces = read.Surfaces } }, Edges: []));
            }
        }

        // The held row at its next version, in the first read surface's words. While a surface is kept for a source that was not read, the row keeps its words.
        private static HomeRow Next(HomeRow current, Read read, HomeDecision decision)
        {
            if (read.KeepWords || read.Seen.Count == 0)
            {
                return current with { Version = current.Version + 1, Decision = decision };
            }

            var lead = read.Seen[0].Row;
            return current with
            {
                Version = current.Version + 1,
                Title = lead.Title,
                Facts = lead.Facts,
                WaitsOn = lead.WaitsOn,
                Links = Links(read.Seen),
                Actions = lead.Actions,
                Decision = decision,
            };
        }

        private static HomeDecision Decision(string key, HomeDecisionFacts facts, IReadOnlyList<HomeSurface> surfaces, List<HomeSighting> seen, HomeDecision? held, string? answeredOn) =>
            new(
                key,
                facts.Digest(),
                facts,
                surfaces,
                seen.Count > 0 ? seen.Min(static s => s.Urgency) : held?.Urgency ?? HomeUrgency.Waiting,
                seen.Count > 0 ? seen[0].NextAction : held?.NextAction ?? string.Empty,
                seen.Find(static s => s.Project is not null)?.Project ?? held?.Project,
                seen.Find(static s => s.Card is not null)?.Card ?? held?.Card,
                answeredOn);

        private static IReadOnlyList<HomeLink> Links(List<HomeSighting> seen) => [.. seen.SelectMany(static s => s.Row.Links).Distinct()];

        // why: the same test as HomeReconcile (why chip, waits-on, actions, links), plus the decision record; a title or an age alone writes nothing
        private static bool Moved(HomeRow current, HomeRow next) =>
            !string.Equals(Why(current), Why(next), StringComparison.Ordinal)
            || !string.Equals(current.WaitsOn, next.WaitsOn, StringComparison.Ordinal)
            || !current.Actions.SequenceEqual(next.Actions, StringComparer.Ordinal)
            || !current.Links.SequenceEqual(next.Links)
            || !next.Decision!.Same(current.Decision);   // why: Next always sets the decision

        private static string? Why(HomeRow row) => row.Facts.FirstOrDefault(static f => f.Kind == HomeFactKind.Why)?.Text;
    }

    // What the read sources say of one held decision in this pass.
    private sealed record Read(List<HomeSighting> Seen, IReadOnlyList<HomeSurface> Surfaces, HomeDecisionFacts Facts, string? Explicitly, bool KeepWords);
}
