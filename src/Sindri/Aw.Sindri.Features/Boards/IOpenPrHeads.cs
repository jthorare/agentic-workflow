using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Features.Boards;

/// <summary>The open PRs of Context's stored records with the repo and branch each comes from, for binding worktrees to PRs (issue 5328).</summary>
internal interface IOpenPrHeads
{
    /// <summary>Reads the open and draft PRs of the repos the GitHub source lists. Stored data only.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The PRs; null when the GitHub source can't be trusted to say what is open (the cases of <see cref="IOpenPrIndex.Closed"/>).</returns>
    public ValueTask<Result<IReadOnlyList<OpenPrHead>?>> Open(CancellationToken cancellationToken);
}
