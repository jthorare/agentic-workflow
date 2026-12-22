namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>Where an address-review node's fix has to show up before the node is done.</summary>
/// <param name="RepoPath">The checkout whose origin holds the PR.</param>
/// <param name="Number">The PR number.</param>
/// <param name="Commit">The fix commit; empty until the session has ended.</param>
/// <param name="Unchanged">True when the session made no commit.</param>
/// <param name="Until">When the wait gives up; set only for the wait.</param>
internal sealed record PrPublication(string RepoPath, int Number, string Commit = "", bool Unchanged = false, DateTimeOffset? Until = null)
{
    /// <summary>True when there is nothing left to wait for: the fix is in or the PR is closed.</summary>
    /// <param name="state">What was read.</param>
    /// <returns>Whether the wait is over.</returns>
    public bool SettledBy(PrPublicationState state) => state.Holds || state.Closed;
}
