using Aw.Kernel;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Checks whether GitHub issues ('GH-&lt;number&gt;') attached to board cards are closed via the connected GitHub account.</summary>
public interface IGitHubIssueStateReader
{
    /// <summary>Returns the subset of <paramref name="issues"/> that GitHub explicitly reports as closed. Unauthenticated, unreachable, or unknown issues are omitted.</summary>
    /// <param name="issues">GitHub issue references with 'GH-&lt;number&gt;' keys and 'owner/name' repositories.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The confirmed closed issue keys (case-insensitive set).</returns>
    public ValueTask<Result<IReadOnlySet<string>>> Closed(IReadOnlyList<BoardIssueRef> issues, CancellationToken cancellationToken);
}
