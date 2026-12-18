using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Resume;

namespace Aw.Sindri.Host.Server;

/// <summary>
/// Reads the checked-out branch of a tracked worktree directly from its '.git' HEAD file when the folder exists on disk,
/// falling back to <see cref="WorktreeRow.Branch"/> when the folder is absent (such as synthetic fixtures).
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
            return worktree.Branch;
        }

        var headPath = await ResolveHeadPath(worktree.Path, cancellationToken).ConfigureAwait(false);
        if (headPath is null || !File.Exists(headPath))
        {
            return worktree.Branch;
        }

        try
        {
            var head = (await File.ReadAllTextAsync(headPath, cancellationToken).ConfigureAwait(false)).Trim();
            return head.StartsWith(RefHeadsPrefix, StringComparison.Ordinal)
                ? head[RefHeadsPrefix.Length..]
                : null;   // detached HEAD
        }
        catch (IOException)   // boundary: unreadable HEAD falls back cleanly to tracked branch
        {
            return worktree.Branch;
        }
    }

    private static async ValueTask<string?> ResolveHeadPath(string worktreePath, CancellationToken cancellationToken)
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

        try
        {
            var line = (await File.ReadAllTextAsync(dotGit, cancellationToken).ConfigureAwait(false)).Trim();
            if (!line.StartsWith(GitDirPrefix, StringComparison.Ordinal))
            {
                return null;
            }

            var target = line[GitDirPrefix.Length..].Trim();
            var resolved = Path.IsPathRooted(target) ? target : Path.GetFullPath(Path.Combine(worktreePath, target));
            return Path.Combine(resolved, "HEAD");
        }
        catch (IOException)
        {
            return null;
        }
    }
}
