using Aw.Kernel;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Checks which tracker issues attached to board cards are closed (GitHub closed issues and Linear completed/canceled issues), so the sweep can archive finished cards automatically.</summary>
public interface IClosedIssueIndex
{
    /// <summary>Returns the subset of <paramref name="issues"/> whose keys are confirmed closed in their tracker. Unknown or unreachable issues are omitted (fail-open).</summary>
    /// <param name="issues">The issues attached to active board cards.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The confirmed closed issue keys (case-insensitive set).</returns>
    public ValueTask<Result<IReadOnlySet<string>>> Closed(IReadOnlyList<BoardIssueRef> issues, CancellationToken cancellationToken);
}
