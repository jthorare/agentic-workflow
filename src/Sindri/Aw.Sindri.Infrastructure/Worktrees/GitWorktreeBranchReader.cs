using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Resume;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// Reads the checked-out branch of a tracked worktree directly from its '.git' HEAD file (supporting both regular '.git' directories and linked worktree '.git' files).
/// Fails closed (returns null) when the worktree folder, '.git', or HEAD is missing, malformed, detached, or unreadable so the branch guard never accepts a stale cached branch.
/// </summary>
internal sealed class GitWorktreeBranchReader : IWorktreeBranchReader
{
    private const string GitDirPrefix = "gitdir:";
    private const string RefHeadsPrefix = "ref: refs/heads/";

    /// <inheritdoc />
    public async ValueTask<Result<string?>> CurrentBranch(WorktreeRow worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        if (string.IsNullOrWhiteSpace(worktree.Path) || !Directory.Exists(worktree.Path))
        {
            return (string?)null;
        }

        var headPath = await ResolveHeadPath(worktree.Path, cancellationToken).ConfigureAwait(false);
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

    private static async ValueTask<string?> ResolveHeadPath(string worktreePath, CancellationToken cancellationToken)
    {
        try
        {
            var dotGit = Path.Combine(worktreePath, ".git");
            if (Directory.Exists(dotGit))
            {
                return Path.Combine(dotGit, "HEAD");
            }

            if (!File.Exists(dotGit))
            {
                return null;
            }

            var line = (await File.ReadAllTextAsync(dotGit, cancellationToken).ConfigureAwait(false)).Trim();
            if (!line.StartsWith(GitDirPrefix, StringComparison.Ordinal))
            {
                return null;
            }

            var target = line[GitDirPrefix.Length..].Trim();
            if (string.IsNullOrEmpty(target))
            {
                return null;
            }

            var resolved = Path.IsPathRooted(target) ? target : Path.GetFullPath(Path.Combine(worktreePath, target));
            return Path.Combine(resolved, "HEAD");
        }
        catch (Exception ex) when (IsPathOrIoError(ex))   // boundary: malformed gitdir or unreadable .git fails closed
        {
            return null;
        }
    }

    private static bool IsPathOrIoError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
