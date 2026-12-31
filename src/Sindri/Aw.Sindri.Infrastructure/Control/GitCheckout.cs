namespace Aw.Sindri.Infrastructure.Control;

/// <summary>
/// One checkout as git describes it, with every claim checked that a scratch directory could make up. A '.git' file, a 'commondir' file and 'core.worktree' are text anyone can write, so a
/// directory belongs to another repository only when that repository's own git folder points back at it. All paths are real paths.
/// </summary>
/// <param name="Top">The working tree's top level, or null when the directory is inside a git folder.</param>
/// <param name="Home">What a profile entry is matched on: the shared git folder for a linked worktree and for a directory inside a git folder, else the top level.</param>
/// <param name="IsGitFolder">Whether <paramref name="Home"/> is a git folder.</param>
internal sealed record GitCheckout(string? Top, string Home, bool IsGitFolder)
{
    // why: git keeps the path as it was typed at 'worktree add', and macOS finds a folder in any letter case
    private static readonly StringComparison _paths = OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>The checkout of <paramref name="directory"/>, or null when a claim doesn't hold.</summary>
    /// <param name="directory">The directory asked about.</param>
    /// <param name="gitDir">Its 'git rev-parse --git-dir'.</param>
    /// <param name="commonDir">Its 'git rev-parse --git-common-dir'.</param>
    /// <param name="top">Its 'git rev-parse --show-toplevel', or null when git names none.</param>
    /// <returns>The checked checkout.</returns>
    internal static GitCheckout? From(string directory, string gitDir, string commonDir, string? top)
    {
        var (at, git, common) = (Real(directory), Real(gitDir), Real(commonDir));
        var root = top is null ? null : Real(top);
        if (root is null || !Within(root, at))   // outside its own top level: 'core.worktree' names another folder
        {
            return Within(common, at) ? new GitCheckout(Top: null, common, IsGitFolder: true) : null;
        }

        if (string.Equals(git, common, StringComparison.Ordinal))
        {
            return new GitCheckout(root, root, IsGitFolder: false);
        }

        return PointsBack(git, common, root) ? new GitCheckout(root, common, IsGitFolder: true) : null;
    }

    /// <summary>The git folder of the checkout at <paramref name="path"/>: its '.git' folder, or the folder its '.git' file names.</summary>
    /// <param name="path">A profile entry's real path.</param>
    /// <returns>The git folder's real path, or null when there is none.</returns>
    internal static string? GitFolderOf(string path)
    {
        const string Prefix = "gitdir:";
        var git = Path.Combine(path, ".git");
        if (Directory.Exists(git))
        {
            return Real(git);
        }

        return Line(git) is { } line && line.StartsWith(Prefix, StringComparison.Ordinal) ? Real(Path.GetFullPath(line[Prefix.Length..].Trim(), path)) : null;
    }

    /// <summary>The real path of <paramref name="path"/>, or the path as written when its links loop.</summary>
    /// <param name="path">A path.</param>
    /// <returns>The path without a trailing separator.</returns>
    internal static string Real(string path) => RealPath.Normal(path);

    // The repository made this worktree: its entry is in the repository's own 'worktrees' folder, and the entry's 'gitdir' file names '.git' in this very top level.
    private static bool PointsBack(string gitDir, string common, string top) =>
        string.Equals(Path.GetDirectoryName(gitDir), Path.Combine(common, "worktrees"), StringComparison.Ordinal)
        && Line(Path.Combine(gitDir, "gitdir")) is { } pointer
        && Path.GetDirectoryName(Path.GetFullPath(pointer, gitDir)) is { } worktree
        && string.Equals(Real(worktree), top, _paths);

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
