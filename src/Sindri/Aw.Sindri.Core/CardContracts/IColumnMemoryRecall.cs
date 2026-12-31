using Aw.Kernel;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Recalls scoped facts from configured memories for a card's column brief.</summary>
public interface IColumnMemoryRecall
{
    /// <summary>Recalls up to <paramref name="limit"/> facts across <paramref name="memoryNames"/> for <paramref name="query"/>, filtered by <paramref name="repo"/> tag when present.</summary>
    /// <param name="memoryNames">The configured memory names to search.</param>
    /// <param name="query">The recall query built from the card and column.</param>
    /// <param name="repo">The board's repository tag (owner/name) to filter by, or null.</param>
    /// <param name="limit">Maximum number of facts to return.</param>
    /// <param name="cancellationToken">Cancels the recall.</param>
    /// <returns>The recalled fact texts.</returns>
    public ValueTask<Result<IReadOnlyList<string>>> Recall(
        IReadOnlyList<string> memoryNames,
        string query,
        string? repo,
        int limit,
        CancellationToken cancellationToken);
}
