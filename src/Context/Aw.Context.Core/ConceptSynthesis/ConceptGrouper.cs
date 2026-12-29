using System.Security.Cryptography;
using System.Text;
using Aw.Context.Core.Vectors;
using Aw.Kernel;

namespace Aw.Context.Core.ConceptSynthesis;

/// <summary>Groups records whose vectors are near each other across sources.</summary>
public static class ConceptGrouper
{
    /// <summary>Joins each record to its near neighbours and keeps the connected groups.</summary>
    /// <param name="records">The record vectors, all of one dimension.</param>
    /// <param name="settings">The knobs.</param>
    /// <param name="scan">The vector scan.</param>
    /// <returns>The groups and every neighbour cosine seen; the scan's error when it fails, or SND-CONTEXT-232 when the vectors differ in dimension.</returns>
    public static Result<GroupingResult> Group(IReadOnlyList<RecordVector> records, GroupingSettings settings, IVectorScan scan) =>
        Group(records, settings, scan, last: null).Map(g => g.Found);

    /// <summary>Groups as <see cref="Group(IReadOnlyList{RecordVector}, GroupingSettings, IVectorScan)"/> does, and finds the same, but compares only what changed since the last grouping.</summary>
    /// <param name="records">The record vectors, one per record key, all of one dimension and in record order.</param>
    /// <param name="settings">The knobs.</param>
    /// <param name="scan">The vector scan.</param>
    /// <param name="last">The lists the last grouping gave back, or null to compare all records.</param>
    /// <returns>What it found and the lists for the next grouping (null when there is no record), or the error.</returns>
    internal static Result<(GroupingResult Found, NeighbourLists? Lists)> Group(IReadOnlyList<RecordVector> records, GroupingSettings settings, IVectorScan scan, NeighbourLists? last)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(scan);
        if (records.Count == 0)
        {
            return (new GroupingResult([], []), null);
        }

        var found = NeighbourSearch.Find(records, settings, scan, last);
        if (found.IsError)
        {
            return found.Error;
        }

        var edges = Edges(found.Value.Lists);
        var parts = new List<List<int>>();
        Split([.. Enumerable.Range(0, records.Count)], edges, settings.MinCosine, settings, parts);

        var groups = parts
            .Select(p => Build(p.Select(i => records[i])))
            .Where(g => g.Members.Count >= settings.MinRecords && g.SourceCount >= settings.MinSources)
            .OrderBy(g => g.Members[0].Record, StringComparer.Ordinal)
            .ToList();
        return (new GroupingResult(groups, [.. edges.Select(e => e.Cosine)]), found.Value);
    }

    // Every pair of near rows once (the scan's score is the cosine: the vectors are unit length).
    private static List<Edge> Edges(IReadOnlyList<IReadOnlyList<Neighbour>> lists)
    {
        var seen = new HashSet<(int, int)>();
        var edges = new List<Edge>();
        for (var i = 0; i < lists.Count; i++)
        {
            foreach (var near in lists[i].Where(n => n.Row != i))
            {
                var pair = (Math.Min(i, near.Row), Math.Max(i, near.Row));
                if (seen.Add(pair))
                {
                    edges.Add(new Edge(pair.Item1, pair.Item2, near.Score));
                }
            }
        }

        return edges;
    }

    // Connected components at the threshold; one over the cap is split again on its own edges at a tighter threshold, until every part fits.
    private static void Split(List<int> nodes, List<Edge> edges, float threshold, GroupingSettings settings, List<List<int>> parts)
    {
        var parent = nodes.ToDictionary(n => n, n => n);
        int Find(int x)
        {
            while (parent[x] != x)
            {
                parent[x] = parent[parent[x]];
                x = parent[x];
            }

            return x;
        }

        foreach (var edge in edges.Where(e => e.Cosine >= threshold))
        {
            parent[Find(edge.A)] = Find(edge.B);
        }

        foreach (var component in nodes.GroupBy(Find).OrderBy(g => g.Key))
        {
            var members = component.ToList();
            if (members.Count <= settings.MaxGroup || members.Count == 1)
            {
                parts.Add(members);
                continue;
            }

            var inside = members.ToHashSet();
            var own = edges.Where(e => e.Cosine >= threshold && inside.Contains(e.A) && inside.Contains(e.B)).ToList();
            Split(members, own, threshold + Math.Max(settings.SplitStep, 0.001f), settings, parts);
        }
    }

    private static ConceptGroup Build(IEnumerable<RecordVector> members)
    {
        var sorted = members.OrderBy(m => m.Record, StringComparer.Ordinal).ToList();
        var text = new StringBuilder();
        foreach (var member in sorted)
        {
            _ = text.Append(member.Record).Append('\t').Append(member.Version).Append('\n');
        }

        return new ConceptGroup(sorted, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()))));
    }

    private sealed record Edge(int A, int B, float Cosine);
}
