using Aw.Kernel;

namespace Aw.Sindri.Features.Search;

/// <summary>The stored tracker issues a search looks through. A port, so this slice names no other's types (ARCH-SLICE-001).</summary>
internal interface ISearchedIssues
{
    /// <summary>Reads the stored issues for the current caller: the one <paramref name="key"/> names, then the newest.</summary>
    /// <param name="key">An issue key the text names, or null.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The issues (none with no tracker set up), or the error of the store.</returns>
    public ValueTask<Result<IReadOnlyList<SearchIssueView>>> Stored(string? key, CancellationToken cancellationToken);
}
