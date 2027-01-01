using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;

namespace Aw.CodeIndex.Infrastructure.Store;

internal sealed partial class SqliteIndexReader
{
    public ValueTask<Result<IReadOnlyList<EmbedCandidate>>> EmbedCandidates(SymbolRef? after, int limit, CancellationToken cancellationToken)
        => SqliteFailure.Guard("Reading the symbols to embed", async () => Results.Success(await PendingRows.Read(connection, after, limit, cancellationToken).ConfigureAwait(false)));

    public ValueTask<Result<EmbeddingProgress>> CountEmbeddings(CancellationToken cancellationToken)
        => SqliteFailure.Guard<EmbeddingProgress>("Counting embeddings", async () => await PendingRows.Count(connection, cancellationToken).ConfigureAwait(false));
}
