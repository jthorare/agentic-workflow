using Aw.CodeIndex.Core.Model;
using Aw.Kernel;
using Microsoft.Data.Sqlite;

namespace Aw.CodeIndex.Infrastructure.Store;

// why: a resolve gives every edge of the repo again, millions of rows of which a merge changes few. Deleting and re-adding them all took most of an index build (issue 5896).
internal sealed partial class SqliteIndexBuild
{
    private const string SymbolIds = "SELECT id, ref FROM symbols";

    private const string StoredEdges = "SELECT rowid, src, line, dst_name, kind, IFNULL(dst, 0), confidence, candidates FROM edges WHERE basis = $basis ORDER BY rowid";

    private const string DeleteEdge = "DELETE FROM edges WHERE rowid = $row";

    private const string InsertByIds = "INSERT OR IGNORE INTO edges(src, dst, dst_name, kind, basis, confidence, line, candidates) "
        + "VALUES ($src, $dst, $name, $kind, $basis, $confidence, $line, $candidates)";

    // one row per call site, as EdgeShares.Of groups them
    private const string SiteShares = "SELECT COUNT(*), TOTAL(unresolved), TOTAL(ambiguous) FROM (SELECT MIN(confidence = $unresolved) AS unresolved, "
        + "MAX(confidence = $ambiguous) AS ambiguous FROM edges WHERE basis = $basis GROUP BY src, dst_name, kind, line)";

    public ValueTask<Result<EdgeShares>> ReadEdgeShares(CancellationToken cancellationToken)
        => SqliteFailure.Guard("Reading the edge shares", async () => await Shares(cancellationToken).ConfigureAwait(false));

    private async Task<Result<EdgeShares>> Shares(CancellationToken cancellationToken)
    {
        var command = Sql.Command(connection, SiteShares)
            .With("$unresolved", StoredNames.Text(Confidence.Unresolved))
            .With("$ambiguous", StoredNames.Text(Confidence.Ambiguous))
            .With("$basis", StoredNames.Text(EdgeBasis.Syntax));
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                _ = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                var sites = reader.GetInt64(0);
                return sites == 0 ? new EdgeShares(0, 0) : new EdgeShares(reader.GetDouble(1) / sites, reader.GetDouble(2) / sites);
            }
        }
    }

    public ValueTask<Result<EdgeSync>> SyncEdges(EdgeBasis basis, IReadOnlyList<EdgeRecord> edges, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(edges);
        return SqliteFailure.Guard("Syncing the edges", async () => await Sync(StoredNames.Text(basis), edges, cancellationToken).ConfigureAwait(false));
    }

    private async Task<Result<EdgeSync>> Sync(string basis, IReadOnlyList<EdgeRecord> edges, CancellationToken cancellationToken)
    {
        var sites = Wanted(edges, await ReadIds(cancellationToken).ConfigureAwait(false));
        var stale = await Compare(basis, sites, cancellationToken).ConfigureAwait(false);
        var missing = new List<(SiteKey Site, SiteRow Row)>();
        foreach (var (key, site) in sites)
        {
            if (site.Differs || site.Stored.Count != site.Wanted.Count)
            {
                stale.AddRange(site.Stored);
                missing.AddRange(site.Wanted.Select(row => (key, row)));
            }
        }

        await Apply(basis, stale, missing, cancellationToken).ConfigureAwait(false);
        return new EdgeSync(stale.Count, missing.Count);
    }

    private async Task<Dictionary<string, long>> ReadIds(CancellationToken cancellationToken)
    {
        var ids = new Dictionary<string, long>(StringComparer.Ordinal);
        var command = Sql.Command(connection, SymbolIds);
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    ids[reader.GetString(1)] = reader.GetInt64(0);
                }
            }
        }

        return ids;
    }

    // The rows the edges stand for, by site, in the order given. As an insert would: a source that is not in the index adds nothing, a target that is not in it is
    // unresolved, and a row that repeats another's target is dropped.
    private static Dictionary<SiteKey, Site> Wanted(IReadOnlyList<EdgeRecord> edges, Dictionary<string, long> ids)
    {
        var sites = new Dictionary<SiteKey, Site>();
        foreach (var edge in edges)
        {
            if (!ids.TryGetValue(edge.Source.Value, out var source))
            {
                continue;
            }

            var key = new SiteKey(source, edge.Line, edge.TargetName, StoredNames.Text(edge.Kind));
            if (!sites.TryGetValue(key, out var site))
            {
                sites[key] = site = new Site();
            }

            var target = edge.Target is { } named && ids.TryGetValue(named.Value, out var id) ? id : 0;
            if (site.Wanted.TrueForAll(row => row.Target != target))
            {
                site.Wanted.Add(new SiteRow(target, StoredNames.Text(edge.Confidence), edge.Candidates));
            }
        }

        return sites;
    }

    // Notes on each site the rows it has stored, and whether they differ from the wanted ones; returns the rows of sites that are not wanted at all.
    private async Task<List<long>> Compare(string basis, Dictionary<SiteKey, Site> sites, CancellationToken cancellationToken)
    {
        var unwanted = new List<long>();
        var command = Sql.Command(connection, StoredEdges).With("$basis", basis);
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var key = new SiteKey(reader.GetInt64(1), reader.GetInt32(2), reader.GetString(3), reader.GetString(4));
                    if (sites.TryGetValue(key, out var site))
                    {
                        site.Note(reader.GetInt64(0), new SiteRow(reader.GetInt64(5), reader.GetString(6), reader.GetInt32(7)));
                    }
                    else
                    {
                        unwanted.Add(reader.GetInt64(0));
                    }
                }
            }
        }

        return unwanted;
    }

    private async Task Apply(string basis, List<long> stale, List<(SiteKey Site, SiteRow Row)> missing, CancellationToken cancellationToken)
    {
        var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var delete = new Stmt(connection, transaction, DeleteEdge, "$row");
            await using (delete.ConfigureAwait(false))
            {
                foreach (var row in stale)
                {
                    _ = await delete.Set("$row", row).Run(cancellationToken).ConfigureAwait(false);
                }
            }

            var insert = new Stmt(connection, transaction, InsertByIds, "$src", "$dst", "$name", "$kind", "$basis", "$confidence", "$line", "$candidates");
            await using (insert.ConfigureAwait(false))
            {
                foreach (var (site, row) in missing)
                {
                    _ = await insert
                        .Set("$src", site.Source)
                        .Set("$dst", row.Target == 0 ? null : row.Target)
                        .Set("$name", site.Name)
                        .Set("$kind", site.Kind)
                        .Set("$basis", basis)
                        .Set("$confidence", row.Confidence)
                        .Set("$line", site.Line)
                        .Set("$candidates", row.Candidates)
                        .Run(cancellationToken).ConfigureAwait(false);
                }
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private readonly record struct SiteKey(long Source, int Line, string Name, string Kind);

    // Target 0 is unresolved: symbol ids start at 1.
    private readonly record struct SiteRow(long Target, string Confidence, int Candidates);

    private sealed class Site
    {
        public List<SiteRow> Wanted { get; } = [];

        public List<long> Stored { get; } = [];

        public bool Differs { get; private set; }

        // rows come in rowid order, which is the order they were written in
        public void Note(long row, SiteRow stored)
        {
            Differs |= Stored.Count >= Wanted.Count || Wanted[Stored.Count] != stored;
            Stored.Add(row);
        }
    }
}
