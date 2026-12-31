using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Launch;

/// <summary>Where a session the owner opens works, and so where its conversation is: a resume starts there (#6425).</summary>
public static class LaunchFolders
{
    /// <summary>The worktree of an open: beside the Steps', never the owner's main checkout (SB5 keeps the git directory protected).</summary>
    /// <param name="repoPath">The repo checkout.</param>
    /// <param name="launch">The launch that opened it.</param>
    /// <returns>The worktree path.</returns>
    public static string Opened(string repoPath, LaunchId launch)
    {
        ArgumentNullException.ThrowIfNull(repoPath);
        return $"{repoPath.TrimEnd('/')}/.claude/worktrees/sindri-open-{launch.Value}";
    }

    /// <summary>The folder an ended launch's conversation began in.</summary>
    /// <param name="repoPath">The repo checkout.</param>
    /// <param name="launch">The ended launch.</param>
    /// <param name="recorded">The folder 'launch.started' recorded; null for a launch from before it did.</param>
    /// <param name="sandboxed">Whether that launch ran in a sandbox: an older one then had its worktree, else it ran in the checkout.</param>
    /// <returns>The folder.</returns>
    public static string Of(string repoPath, LaunchId launch, string? recorded, bool sandboxed) =>
        recorded ?? (sandboxed ? Opened(repoPath, launch) : repoPath);

    /// <summary>The branch of an open's worktree.</summary>
    /// <param name="launch">The launch that opened it.</param>
    /// <returns>The branch name.</returns>
    public static string Branch(LaunchId launch) => $"sindri/open/{launch.Value}/work";
}
