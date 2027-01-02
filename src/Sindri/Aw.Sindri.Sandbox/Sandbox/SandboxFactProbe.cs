using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Infrastructure.Sandbox;

#pragma warning disable MA0182 // why: Aw.Sindri.Launch uses it through InternalsVisibleTo, and MA0182 only looks inside this assembly
/// <summary>
/// Probes a launch's worktree on disk for the sandbox plan (<see cref="WorktreeFacts"/>), so Core decides from plain values and reads no file. Every comparison is by real path: a worktree
/// reached through a symlink, or one whose real path is not the path the launch names, gets no trusted root, and the plan then refuses it (SND-LAUNCH-015) unless it sits inside the repo.
/// </summary>
internal static class SandboxFactProbe
{
    private const string GitdirPrefix = "gitdir:";
    private const int MaxGitFile = 4096;

    /// <summary>Probes the worktree.</summary>
    /// <param name="repo">The repo's main checkout.</param>
    /// <param name="gitCommonDir">The repo's git directory.</param>
    /// <param name="worktree">The launch's worktree, or null for a session with none.</param>
    /// <param name="worktreeRoot">The repo's worktree root as the host resolved it ($AW_WORKTREE_ROOT, the profile, the default), or null when none could be resolved.</param>
    /// <returns>The facts; <see cref="WorktreeFacts.None"/> when there is no worktree.</returns>
    internal static WorktreeFacts Probe(string repo, string gitCommonDir, string? worktree, string? worktreeRoot)
    {
        if (worktree is null || !Directory.Exists(worktree))
        {
            return WorktreeFacts.None;
        }

        var real = Real(worktree);
        var git = Path.Combine(worktree, ".git");
        var standalone = Directory.Exists(git) && new DirectoryInfo(git).LinkTarget is null;
        return new WorktreeFacts(
            IsStandaloneClone: standalone,
            VerifiedExternalRoot: string.Equals(real, worktree.TrimEnd('/'), StringComparison.Ordinal) ? ExternalRoot(real, repo, worktreeRoot) : null,
            GitdirName: standalone ? null : GitdirName(git, gitCommonDir));
    }

    // The worktree's real path must sit strictly below '<repo>.clove' or the worktree root, each by its own real path.
    private static string? ExternalRoot(string? worktree, string repo, string? worktreeRoot)
    {
        if (worktree is null)
        {
            return null;
        }

        string?[] candidates = [Real(repo.TrimEnd('/') + ".clove"), worktreeRoot is null ? null : Real(worktreeRoot)];
        return candidates.FirstOrDefault(root => root is { Length: > 1 } && Directory.Exists(root) && worktree.StartsWith(root + "/", StringComparison.Ordinal));
    }

    /// <summary>The folder name under '&lt;git&gt;/worktrees/' that the '.git' file's 'gitdir:' line names; null when the file is missing, a link, too long, or points anywhere else.</summary>
    internal static string? GitdirName(string gitFile, string gitCommonDir)
    {
        var file = new FileInfo(gitFile);
        if (!file.Exists || file.LinkTarget is not null || file.Length > MaxGitFile)
        {
            return null;
        }

        var line = File.ReadLines(gitFile).FirstOrDefault()?.Trim();
        if (line is null || !line.StartsWith(GitdirPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var gitdir = Real(line[GitdirPrefix.Length..].Trim());
        var worktrees = Real(Path.Combine(gitCommonDir, "worktrees"));
        return gitdir is not null && worktrees is not null && string.Equals(Path.GetDirectoryName(gitdir), worktrees, StringComparison.Ordinal) ? Path.GetFileName(gitdir) : null;
    }

    private static string? Real(string path) => RealPath.Of(path)?.TrimEnd('/');
}
