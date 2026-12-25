using Aw.Context.Core.Graph;
using Aw.Kernel;
using Aw.Kernel.Data;

namespace Aw.Context.Infrastructure.Graph;

/// <summary>Reads one map version's graph: nodes, edges and decisions with their evidence and aliases.</summary>
internal static class GraphReads
{
    public static async ValueTask<Result<GraphSnapshot>> Version(ISqliteSession session, int version, CancellationToken cancellationToken)
    {
        SqlStatement Of(string sql) => new(sql, c => c.Bind("$v", version));

        // The evidence first, so a node or an edge is made once, with it.
        var pool = new GraphPool();
        var nodeEvidence = await SqliteQueries.List(session, Of(GraphSql.SelectNodeEvidence), GraphRows.NodeEvidence(pool), cancellationToken).ConfigureAwait(false);
        var edgeEvidence = await SqliteQueries.List(session, Of(GraphSql.SelectEdgeEvidence), GraphRows.EdgeEvidence(pool), cancellationToken).ConfigureAwait(false);
        if (nodeEvidence.IsError || edgeEvidence.IsError)
        {
            return nodeEvidence.IsError ? nodeEvidence.Error : edgeEvidence.Error;
        }

        var nodes = await SqliteQueries.List(session, Of(GraphSql.SelectNodes), GraphRows.Node(pool, Group(nodeEvidence.Value, StringComparer.Ordinal)), cancellationToken).ConfigureAwait(false);
        var edges = await SqliteQueries.List(session, Of(GraphSql.SelectEdges), GraphRows.Edge(pool, Group(edgeEvidence.Value, EqualityComparer<long>.Default)), cancellationToken).ConfigureAwait(false);
        var aliases = await SqliteQueries.List(session, Of(GraphSql.SelectAliases), GraphRows.Alias(pool), cancellationToken).ConfigureAwait(false);
        var decisions = await SqliteQueries.List(session, Of(GraphSql.SelectDecisions), GraphRows.Decision, cancellationToken).ConfigureAwait(false);
        if (new[] { Fail(nodes), Fail(edges), Fail(aliases), Fail(decisions) }.FirstOrDefault(e => e is not null) is { } error)
        {
            return error;
        }

        return new GraphSnapshot([.. nodes.Value], [.. edges.Value], aliases.Value, decisions.Value);
    }

    // The rows come ordered by owner, so one owner's rows are one run.
    private static Dictionary<TOwner, IReadOnlyList<EvidenceRef>> Group<TOwner>(IReadOnlyList<(TOwner Owner, EvidenceRef Evidence)> rows, IEqualityComparer<TOwner> same)
        where TOwner : notnull
    {
        var grouped = new Dictionary<TOwner, IReadOnlyList<EvidenceRef>>(same);
        for (int start = 0, end = 0; start < rows.Count; start = end)
        {
            while (end < rows.Count && same.Equals(rows[end].Owner, rows[start].Owner))
            {
                end++;
            }

            var run = new EvidenceRef[end - start];
            for (var i = 0; i < run.Length; i++)
            {
                run[i] = rows[start + i].Evidence;
            }

            grouped.Add(rows[start].Owner, run);
        }

        return grouped;
    }

    private static Error? Fail<T>(Result<T> result) => result.IsError ? result.Error : null;
}
