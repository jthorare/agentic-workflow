using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Ports;
using Aw.Kernel;

namespace Aw.CodeIndex.Infrastructure.Store;

// The duplicate check's read (issue 4928): clone candidates of a symbol that is not in the index, by its shape and band keys.
internal sealed partial class SqliteIndexReader
{
    private const string ShapeExact = "SELECT " + HitColumns + " FROM symbols s WHERE s.shape_hash = $shape AND s.token_count >= $min ORDER BY s.ref LIMIT $limit";

    private const string BandMembers = "SELECT " + HitColumns + ", s.minhash FROM symbols s WHERE s.minhash IS NOT NULL AND s.id IN ("
        + "SELECT b.symbol_id FROM bands b WHERE b.key = $key) ORDER BY s.ref LIMIT $limit";

    public ValueTask<Result<CloneCandidates>> ShapeMatches(ShapeProbe probe, CancellationToken cancellationToken)
        => SqliteFailure.Guard("Finding shape matches", async () => await FindShapes(probe, cancellationToken).ConfigureAwait(false));

    private async ValueTask<Result<CloneCandidates>> FindShapes(ShapeProbe probe, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(probe);
        List<SymbolHit> exact = [];
        if (probe.ShapeHash.Length > 0)
        {
            var command = Sql.Command(connection, ShapeExact).With("$shape", probe.ShapeHash).With("$min", probe.MinTokens).With("$limit", MaxCloneCandidates);
            await using (command.ConfigureAwait(false))
            {
                exact = [.. await ReadHits(command, cancellationToken).ConfigureAwait(false)];
            }
        }

        var banded = new Dictionary<string, MinHashCandidate>(StringComparer.Ordinal);
        var keys = probe.MinHash.IsEmpty ? [] : probe.BandKeys.Distinct(StringComparer.Ordinal).ToList();
        foreach (var key in keys)
        {
            var command = Sql.Command(connection, BandMembers).With("$key", key).With("$limit", MaxCloneCandidates);
            await using (command.ConfigureAwait(false))
            {
                foreach (var found in await ReadBanded(command, cancellationToken).ConfigureAwait(false))
                {
                    _ = banded.TryAdd(found.Symbol.Ref.Value, found);
                }
            }
        }

        var ordered = banded.Values.OrderBy(b => b.Symbol.Ref.Value, StringComparer.Ordinal).Take(MaxCloneCandidates).ToList();
        return new CloneCandidates(exact, probe.MinHash, ordered);
    }
}
