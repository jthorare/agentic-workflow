using Aw.Kernel;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Reads the stored sub-issues behind a board's cards (#6090).</summary>
public interface IBoardSubtaskReader
{
    /// <summary>Reads the sub-issues that <paramref name="keys"/> name, either as the parent or as the child, for the current caller.</summary>
    /// <param name="keys">Issue keys, 'ENG-12'.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The sub-issues and when they were last read, or the error the store gave.</returns>
    public ValueTask<Result<IssueSubtaskRead>> Read(IReadOnlyList<string> keys, CancellationToken cancellationToken);
}
