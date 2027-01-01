using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;
using Microsoft.Data.Sqlite;

namespace Aw.CodeIndex.Infrastructure.Store;

internal sealed partial class SqliteIndexBuild
{
    private const string InsertVector = "INSERT OR REPLACE INTO embeddings(symbol_id, model, vector) SELECT id, $model, $vector FROM symbols WHERE ref = $ref";

    private const string DropBody = "DELETE FROM bodies WHERE symbol_id = (SELECT id FROM symbols WHERE ref = $ref)";

    public ValueTask<Result<Unit>> ReplaceGraph(GraphSnapshot graph, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return SqliteFailure.Guard("Replacing the graph", async () => await WriteGraph(graph, cancellationToken).ConfigureAwait(false));
    }

    public ValueTask<Result<IReadOnlyList<EmbedCandidate>>> EmbedCandidates(SymbolRef? after, int limit, CancellationToken cancellationToken)
        => SqliteFailure.Guard("Reading the symbols to embed", async () => Results.Success(await PendingRows.Read(connection, after, limit, cancellationToken).ConfigureAwait(false)));

    public ValueTask<Result<Unit>> WriteEmbeddings(IReadOnlyList<EmbeddingRecord> vectors, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(vectors);
        return SqliteFailure.Guard("Writing embeddings", async () => await InsertVectors(vectors, cancellationToken).ConfigureAwait(false));
    }

    public ValueTask<Result<EmbeddingProgress>> CountEmbeddings(CancellationToken cancellationToken)
        => SqliteFailure.Guard<EmbeddingProgress>("Counting embeddings", async () => await PendingRows.Count(connection, cancellationToken).ConfigureAwait(false));

    private async Task<Result<Unit>> WriteGraph(GraphSnapshot graph, CancellationToken cancellationToken)
    {
        var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            _ = await Sql.Run(connection, "DELETE FROM graph_edges", cancellationToken, transaction).ConfigureAwait(false);
            _ = await Sql.Run(connection, "DELETE FROM graph_nodes", cancellationToken, transaction).ConfigureAwait(false);
            var node = new Stmt(connection, transaction, "INSERT OR REPLACE INTO graph_nodes(id, file, name, line, community) VALUES ($id, $file, $name, $line, $community)", "$id", "$file", "$name", "$line", "$community");
            await using (node.ConfigureAwait(false))
            {
                foreach (var n in graph.Nodes)
                {
                    _ = await node.Set("$id", n.NodeKey).Set("$file", n.File).Set("$name", n.Name).Set("$line", n.Line).Set("$community", n.Community).Run(cancellationToken).ConfigureAwait(false);
                }
            }

            var edge = new Stmt(connection, transaction, "INSERT INTO graph_edges(src, dst, relation, confidence) VALUES ($src, $dst, $relation, $confidence)", "$src", "$dst", "$relation", "$confidence");
            await using (edge.ConfigureAwait(false))
            {
                foreach (var e in graph.Edges)
                {
                    _ = await edge.Set("$src", e.Source).Set("$dst", e.Target).Set("$relation", e.Relation).Set("$confidence", e.Confidence).Run(cancellationToken).ConfigureAwait(false);
                }
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        return Unit.Value;
    }

    private async Task<Result<Unit>> InsertVectors(IReadOnlyList<EmbeddingRecord> vectors, CancellationToken cancellationToken)
    {
        var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var insert = new Stmt(connection, transaction, InsertVector, "$ref", "$model", "$vector");
            await using (insert.ConfigureAwait(false))
            {
                var drop = new Stmt(connection, transaction, DropBody, "$ref");
                await using (drop.ConfigureAwait(false))
                {
                    foreach (var vector in vectors)
                    {
                        // The body goes only when the vector was stored, so a ref that names no symbol changes nothing.
                        var stored = await insert.Set("$ref", vector.Symbol.Value).Set("$model", vector.Model).Set("$vector", VectorCodec.Encode(vector.Vector.Span)).Run(cancellationToken).ConfigureAwait(false);
                        if (stored > 0)
                        {
                            _ = await drop.Set("$ref", vector.Symbol.Value).Run(cancellationToken).ConfigureAwait(false);
                        }
                    }
                }
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        return Unit.Value;
    }
}
