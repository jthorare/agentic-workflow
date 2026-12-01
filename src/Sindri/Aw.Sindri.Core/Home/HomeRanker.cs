using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Home;

/// <summary>The pure rank of Home rows (home spec §4.1 and §4.2): blocks N from the edges, then the sort key.</summary>
public static class HomeRanker
{
    /// <summary>The most dependents a row shows as its blocks number.</summary>
    public const int MaxBlocks = 99;

    /// <summary>The most dependents a row keeps in its blocks list for the peek.</summary>
    public const int MaxBlocksList = 20;

    /// <summary>The most edges the walk follows from a row.</summary>
    public const int MaxHops = 3;

    /// <summary>Ranks the rows: fills each row's blocks, weight, since rank, position and blocks list, and returns them in rank order.</summary>
    /// <param name="rows">The rows to rank.</param>
    /// <param name="edges">The edges, from an object to the object that waits on it.</param>
    /// <param name="weights">The reason weights.</param>
    /// <returns>The rows, best first.</returns>
    public static IReadOnlyList<HomeRow> Compute(IReadOnlyList<HomeRow> rows, IReadOnlyList<HomeEdge> edges, HomeWeights weights)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(edges);
        ArgumentNullException.ThrowIfNull(weights);
        var graph = new Graph(rows, edges);
        var sinceRanks = SinceRanks(rows);
        var scored = rows
            .Select(r => Scored(r, graph, weights.Of(r.Kind), sinceRanks[r.Id.Value]))
            .OrderByDescending(static r => r.Rank.Blocks)
            .ThenByDescending(static r => r.Rank.Weight)
            .ThenBy(static r => r.Since)
            .ThenBy(static r => r.Id.Value, StringComparer.Ordinal)
            .ToList();
        return [.. scored.Select(static (r, i) => r with { Rank = r.Rank with { Position = i + 1 } })];
    }

    private static HomeRow Scored(HomeRow row, Graph graph, int weight, int sinceRank)
    {
        var dependents = graph.Dependents(row.Id.Value);
        var list = dependents.Take(MaxBlocksList).ToList();
        return row with
        {
            Rank = new HomeRank(Math.Min(dependents.Count, MaxBlocks), weight, sinceRank, 0),
            BlocksList = list,
        };
    }

    private static Dictionary<string, int> SinceRanks(IReadOnlyList<HomeRow> rows)
    {
        var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
        var ordered = rows.OrderBy(static r => r.Since).ThenBy(static r => r.Id.Value, StringComparer.Ordinal);
        foreach (var row in ordered)
        {
            ranks[row.Id.Value] = ranks.Count + 1;
        }

        return ranks;
    }

    private static string Via(HomeEdgeKind kind) => kind switch
    {
        HomeEdgeKind.ItemOf => "item-of",
        HomeEdgeKind.Closes => "closes",
        HomeEdgeKind.Stacked => "stacked",
        HomeEdgeKind.MergeOrder => "merge-order",
        HomeEdgeKind.ChildRun => "child-run",
        HomeEdgeKind.Blocks => "blocks",
        HomeEdgeKind.ThreadAbout => "thread-about",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, message: null),
    };

    /// <summary>The edges by source, and the rows by id, for the walk.</summary>
    private sealed class Graph
    {
        private readonly Dictionary<string, List<HomeEdge>> _out = new(StringComparer.Ordinal);
        private readonly Dictionary<string, HomeRow> _rows = new(StringComparer.Ordinal);

        public Graph(IReadOnlyList<HomeRow> rows, IReadOnlyList<HomeEdge> edges)
        {
            foreach (var row in rows)
            {
                _rows[row.Id.Value] = row;
            }

            foreach (var edge in edges)
            {
                if (!_out.TryGetValue(edge.From, out var list))
                {
                    _out[edge.From] = list = [];
                }

                list.Add(edge);
            }
        }

        /// <summary>The objects that wait on <paramref name="start"/>, within <see cref="MaxHops"/> hops, each once, nearest first.</summary>
        /// <param name="start">The object's id.</param>
        /// <returns>The dependents, one per object.</returns>
        public List<HomeBlocked> Dependents(string start)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal) { start };
            var found = new List<HomeBlocked>();
            var frontier = new List<string> { start };
            for (var hop = 0; hop < MaxHops && frontier.Count > 0; hop++)
            {
                frontier = Step(frontier, seen, found);
            }

            return found;
        }

        private List<string> Step(List<string> frontier, HashSet<string> seen, List<HomeBlocked> found)
        {
            var next = new List<string>();
            foreach (var edge in frontier.SelectMany(id => _out.GetValueOrDefault(id) ?? []))
            {
                if (IsDone(edge.To) || !seen.Add(edge.To))
                {
                    continue;
                }

                found.Add(new HomeBlocked(HomeRowId.From(edge.To), _rows.TryGetValue(edge.To, out var row) ? row.Title : edge.To, Via(edge.Edge)));
                next.Add(edge.To);
            }

            return next;
        }

        private bool IsDone(string id) => _rows.TryGetValue(id, out var row) && row.State == HomeState.Done;
    }
}
