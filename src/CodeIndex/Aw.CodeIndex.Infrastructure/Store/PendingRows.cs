using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Values;
using Microsoft.Data.Sqlite;

namespace Aw.CodeIndex.Infrastructure.Store;

/// <summary>What is left to embed in an index file, read the same way from a build file and from a published one.</summary>
internal static class PendingRows
{
    private const string Candidates = "SELECT s.ref, s.name, s.signature, b.text "
        + "FROM bodies b JOIN symbols s ON s.id = b.symbol_id LEFT JOIN embeddings e ON e.symbol_id = s.id "
        + "WHERE e.symbol_id IS NULL AND s.ref > $after "
        + "ORDER BY s.ref LIMIT $limit";

    private const string Embedded = "SELECT COUNT(*) FROM embeddings WHERE length(vector) > 0";

    private const string Embeddable = "SELECT COUNT(*) FROM symbols s WHERE EXISTS (SELECT 1 FROM bodies b WHERE b.symbol_id = s.id) OR EXISTS (SELECT 1 FROM embeddings e WHERE e.symbol_id = s.id)";

    // a marker row (an empty vector) is a symbol the model refused even alone (#3128)
    private const string Refused = "SELECT COUNT(*) FROM embeddings WHERE length(vector) = 0";

    internal static async Task<IReadOnlyList<EmbedCandidate>> Read(SqliteConnection connection, SymbolRef? after, int limit, CancellationToken cancellationToken)
    {
        var found = new List<EmbedCandidate>();
        var command = Sql.Command(connection, Candidates).With("$after", after?.Value ?? string.Empty).With("$limit", Math.Max(limit, 0));
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    found.Add(new EmbedCandidate(
                        SymbolRef.TryFrom(reader.GetString(0), out var symbol) ? symbol : throw new InvalidDataException("a stored symbol ref is invalid"),
                        reader.GetString(1),
                        reader.GetString(2),
                        reader.GetString(3)));
                }
            }
        }

        return found;
    }

    internal static async Task<EmbeddingProgress> Count(SqliteConnection connection, CancellationToken cancellationToken)
        => new(
            (int)await Sql.Count(connection, Embedded, cancellationToken).ConfigureAwait(false),
            (int)await Sql.Count(connection, Embeddable, cancellationToken).ConfigureAwait(false))
        {
            Refused = (int)await Sql.Count(connection, Refused, cancellationToken).ConfigureAwait(false),
        };
}
