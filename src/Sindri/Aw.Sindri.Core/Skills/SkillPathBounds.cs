namespace Aw.Sindri.Core.Skills;

/// <summary>Where the path outputs of a skill's result may lie (issue 4967), and how a path's links are resolved: the file system comes in as a function.</summary>
/// <param name="folders">The allowed folders, as the launch names them.</param>
/// <param name="realPath">The path with every link and '..' resolved as the file system would, or null when it can't be.</param>
public sealed class SkillPathBounds(IReadOnlyList<string> folders, Func<string, string?> realPath)
{
    /// <summary>The allowed folders.</summary>
    public IReadOnlyList<string> Folders { get; } = folders;

    /// <summary>Resolves a path.</summary>
    public Func<string, string?> RealPath { get; } = realPath;

    /// <summary>Whether the real path of a file is one of the real folders, or lies under one.</summary>
    /// <param name="path">An absolute path.</param>
    /// <returns>True when it does.</returns>
    public bool Allows(string path) =>
        RealPath(path) is { } real && Folders.Any(folder => RealPath(folder) is { } root && Under(real, root));

    // why: the separator keeps a sibling whose name only starts with the folder's ('run-2' beside 'run') outside
    private static bool Under(string path, string folder) =>
        string.Equals(path, folder, StringComparison.Ordinal) || path.StartsWith(folder.TrimEnd('/') + "/", StringComparison.Ordinal);
}
