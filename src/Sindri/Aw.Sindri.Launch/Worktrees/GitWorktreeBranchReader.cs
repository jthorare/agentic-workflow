using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Resume;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// Reads the checked-out branch of a tracked worktree directly from its '.git' HEAD file (supporting both regular '.git' directories and linked worktree '.git' files).
/// Fails closed (returns null) when the worktree folder, '.git', or HEAD is missing, malformed, detached, or unreadable so the branch guard never accepts a stale cached branch.
/// </summary>
internal sealed class GitWorktreeBranchReader : IWorktreeBranchReader
{
    private const string RefHeadsPrefix = "ref: refs/heads/";

    /// <inheritdoc />
    public async ValueTask<Result<string?>> CurrentBranch(WorktreeRow worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        if (string.IsNullOrWhiteSpace(worktree.Path) || !Directory.Exists(worktree.Path))
        {
            return (string?)null;
        }

        var headPath = ResolveHeadPath(worktree.Path);
        if (headPath is null || !File.Exists(headPath))
        {
            return (string?)null;
        }

        try
        {
            var head = (await File.ReadAllTextAsync(headPath, cancellationToken).ConfigureAwait(false)).Trim();
            return head.StartsWith(RefHeadsPrefix, StringComparison.Ordinal)
                ? head[RefHeadsPrefix.Length..]
                : null;   // detached HEAD
        }
        catch (Exception ex) when (IsPathOrIoError(ex))   // boundary: unreadable/malformed HEAD fails closed
        {
            return (string?)null;
        }
    }

    private static string? ResolveHeadPath(string worktreePath)
    {
        try
        {
            return DotGit.Folder(worktreePath) is { } git ? Path.Combine(git, "HEAD") : null;
        }
        catch (Exception ex) when (IsPathOrIoError(ex))   // boundary: malformed gitdir or unreadable .git fails closed
        {
            return null;
        }
    }

    private static bool IsPathOrIoError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
