namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>Where an address-review node's fix has to show up before the node is done.</summary>
/// <param name="RepoPath">The checkout whose origin holds the PR.</param>
/// <param name="Number">The PR number.</param>
/// <param name="Commit">The fix commit; empty until the session has ended.</param>
/// <param name="Unchanged">True when the session made no commit.</param>
/// <param name="Until">When the wait gives up; set only for the wait.</param>
internal sealed record PrPublication(string RepoPath, int Number, string Commit = "", bool Unchanged = false, DateTimeOffset? Until = null)
{
    /// <summary>Whether the step made no commit. A continued step (it has a saved branch) never reads as one: the interrupted run may have committed before this session started.</summary>
    /// <param name="started">The launch.</param>
    /// <param name="commit">The head the session left.</param>
    /// <param name="emptyDiff">Read when the start head is unknown.</param>
    /// <returns>Whether nothing was changed.</returns>
    public static bool MadeNothing(AgentNodeLaunched started, string commit, bool emptyDiff) =>
        started.Branch is null && (started.Launched.StartHead is { } start ? string.Equals(start, commit, StringComparison.OrdinalIgnoreCase) : emptyDiff);

    /// <summary>True when there is nothing left to wait for: the fix is in or the PR is closed.</summary>
    /// <param name="state">What was read.</param>
    /// <returns>Whether the wait is over.</returns>
    public static bool SettledBy(PrPublicationState state) => state.Holds || state.Closed;
}
