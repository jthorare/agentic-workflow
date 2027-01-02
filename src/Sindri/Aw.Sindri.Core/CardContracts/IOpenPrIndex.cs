using Aw.Kernel;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Which PRs Context's stored records say closed: the closed-PR sweep (D14) asks it about the PRs worktrees are bound to, Home about the PRs its rows name (issue 5250).</summary>
public interface IOpenPrIndex
{
    /// <summary>Reads which of <paramref name="prs"/> a stored record says closed or merged. A PR with no stored record is not in the answer: no record is "not known", never "closed".</summary>
    /// <param name="prs">The PRs to ask about ('owner/name#42').</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// The closed PRs ('owner/name#42', the repo in lower case), each with whether it merged and its head commit sha when merged; null when the GitHub source can't be trusted to say a PR closed (none, not usable, no full
    /// read yet, or its last pull failed).
    /// </returns>
    public ValueTask<Result<IReadOnlyDictionary<string, ClosedPull>?>> Closed(IReadOnlyList<string> prs, CancellationToken cancellationToken);
}
