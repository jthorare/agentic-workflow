using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// The note that a checkout was started at a path and not yet seen to finish: a file in the repo's common git folder, written before the 'git worktree add'. It goes when the add ends by itself,
/// when nothing of a cut-off add is left, or when the tree that stays is locked with its reason. So a tree stays refused when that lock can't be written, or when Sindri is stopped meanwhile.
/// </summary>
internal static class UnfinishedMark
{
    private const string Folder = "sindri-unfinished";

    /// <summary>Writes the note.</summary>
    /// <param name="repoRoot">The repo the add runs in.</param>
    /// <param name="path">The tree's folder.</param>
    /// <param name="cancellationToken">Cancels the git call and the write.</param>
    /// <returns>Null when it is written, or SND-WT-003: no checkout is started then.</returns>
    internal static async Task<Error?> Set(string repoRoot, string path, CancellationToken cancellationToken)
    {
        if (await FileFor(repoRoot, path, cancellationToken).ConfigureAwait(false) is not { } file)
        {
            return SindriErrors.WorktreeGitFailed.With($"git can't find the git folder of {repoRoot}, so no checkout is started at {path}");
        }

        try
        {
            _ = Directory.CreateDirectory(Path.GetFullPath(Path.Combine(file, "..")));
            await File.WriteAllTextAsync(file, path, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.WorktreeGitFailed.With($"{file} can't be written, so no checkout is started at {path}: {e.Message}");
        }
    }

    /// <summary>Takes the note away. One that can't be deleted stays, and the tree's refusal names it.</summary>
    /// <param name="repoRoot">The repo the add ran in.</param>
    /// <param name="path">The tree's folder.</param>
    internal static async Task Clear(string repoRoot, string path)
    {
        if (await FileFor(repoRoot, path, CancellationToken.None).ConfigureAwait(false) is not { } file)
        {
            return;
        }

        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // boundary: the tree stays refused, and the refusal says which file to delete
        }
    }

    /// <summary>The note about a tree, or null when there is none.</summary>
    /// <param name="admin">The tree's folder under the common git folder's 'worktrees'.</param>
    /// <param name="worktree">The tree's folder.</param>
    /// <returns>The note's file.</returns>
    internal static string? For(string admin, string worktree)
    {
        var folder = Path.GetFullPath(Path.Combine(admin, "..", "..", Folder));
        if (!Directory.Exists(folder))
        {
            return null;
        }

        var wanted = GitWorktrees.Normal(worktree);
        return Directory.EnumerateFiles(folder).FirstOrDefault(f => Noted(f) is { } noted && string.Equals(GitWorktrees.Normal(noted), wanted, StringComparison.Ordinal));
    }

    private static string? Noted(string file)
    {
        try
        {
            return File.ReadAllText(file) is { Length: > 0 } path ? path : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;   // boundary: a note that went a moment ago; one that can't be read names no tree
        }
    }

    private static async Task<string?> FileFor(string repoRoot, string path, CancellationToken cancellationToken)
    {
        var common = await GitProcess.Run(repoRoot, ["rev-parse", "--path-format=absolute", "--git-common-dir"], cancellationToken).ConfigureAwait(false);
        return common.Exit == 0 && common.Output.Length > 0
            ? Path.Combine(common.Output, Folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path))))
            : null;
    }
}
