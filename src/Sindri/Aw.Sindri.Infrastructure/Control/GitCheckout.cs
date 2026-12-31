namespace Aw.Sindri.Infrastructure.Control;

/// <summary>
/// One checkout as git describes it, with every claim checked that a scratch directory could make up. A '.git' file, a 'commondir' file and 'core.worktree' are text anyone can write, so a
/// directory belongs to another repository only when that repository's own git folder points back at it. A directory whose claim doesn't hold counts for its own place only. All paths are real paths.
/// </summary>
/// <param name="Top">The working tree's top level, or null when git names none that holds the directory (a bare repo, a directory inside a git folder).</param>
/// <param name="Home">What a profile entry is matched on: the shared git folder for a linked worktree and for a directory inside a git folder, else the top level or the directory itself.</param>
/// <param name="IsGitFolder">Whether <paramref name="Home"/> is a git folder.</param>
internal sealed record GitCheckout(string? Top, string Home, bool IsGitFolder)
{
    // why: git keeps the path as it was typed at 'worktree add', and macOS finds a folder in any letter case
    private static readonly StringComparison _paths = OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>The checkout of <paramref name="directory"/>.</summary>
    /// <param name="directory">The directory asked about.</param>
    /// <param name="gitDir">Its 'git rev-parse --git-dir'.</param>
    /// <param name="commonDir">Its 'git rev-parse --git-common-dir'.</param>
    /// <param name="top">Its 'git rev-parse --show-toplevel', or null when git names none.</param>
    /// <returns>The checked checkout.</returns>
    internal static GitCheckout From(string directory, string gitDir, string commonDir, string? top)
    {
        var (at, git, common) = (RealPath.Normal(directory), RealPath.Normal(gitDir), RealPath.Normal(commonDir));
        var root = top is null ? null : RealPath.Normal(top);
        if (root is null || !Within(root, at))   // outside its own top level: 'core.worktree' names another folder
        {
            return Within(common, at) ? new GitCheckout(Top: null, common, IsGitFolder: true) : new GitCheckout(Top: null, at, IsGitFolder: false);
        }

        return !string.Equals(git, common, StringComparison.Ordinal) && PointsBack(git, common, root)
            ? new GitCheckout(root, common, IsGitFolder: true)
            : new GitCheckout(root, root, IsGitFolder: false);
    }

    /// <summary>Whether <see cref="Home"/> is the git folder of the checkout at <paramref name="path"/>, or the git folder of one of its submodules.</summary>
    /// <param name="path">A profile entry's real path.</param>
    /// <returns>True for a worktree of that checkout, or of its submodule.</returns>
    internal bool SharesGitFolderOf(string path)
    {
        if (!IsGitFolder || GitFolder(path) is not { } git)
        {
            return false;
        }

        return string.Equals(git, Home, StringComparison.Ordinal) || Home.StartsWith(Path.Combine(git, "modules") + "/", StringComparison.Ordinal);
    }

    private static string? GitFolder(string path)
    {
        try
        {
            return DotGit.Folder(path) is { } git ? RealPath.Normal(git) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The repository made this worktree: its entry is in the repository's own 'worktrees' folder, and the entry's 'gitdir' file names '.git' in this very top level.
    private static bool PointsBack(string gitDir, string common, string top) =>
        string.Equals(Path.GetDirectoryName(gitDir), Path.Combine(common, "worktrees"), StringComparison.Ordinal)
        && Line(Path.Combine(gitDir, "gitdir")) is { } pointer
        && Path.GetDirectoryName(Path.GetFullPath(pointer, gitDir)) is { } worktree
        && string.Equals(RealPath.Normal(worktree), top, _paths);

    private static bool Within(string parent, string path) =>
        string.Equals(parent, path, _paths) || path.StartsWith(Path.TrimEndingDirectorySeparator(parent) + "/", _paths);

    private static string? Line(string file)
    {
        try
        {
            return File.Exists(file) && File.ReadAllText(file).Trim() is { Length: > 0 } text ? text : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
