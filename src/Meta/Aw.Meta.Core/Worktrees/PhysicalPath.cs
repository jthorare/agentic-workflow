using Aw.Meta.Core.Ports;

namespace Aw.Meta.Core.Worktrees;

/// <summary>Compares two spellings of a worktree's directory: git lists a tree without symbolic links, while a person or a script may name it through one (#5353, macOS's /tmp).</summary>
internal static class PhysicalPath
{
    /// <summary>The normalized path with every symbolic link in it followed.</summary>
    /// <param name="files">Follows the links.</param>
    /// <param name="path">The path.</param>
    /// <returns>The physical path.</returns>
    internal static string Of(IWorktreeFiles files, string path)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(path);
        return WorktreeRoots.Normalize(files.Resolve(path));
    }

    /// <summary>Whether two paths name one directory. Equal text is enough; only a difference reads the links.</summary>
    /// <param name="files">Follows the links.</param>
    /// <param name="a">One path.</param>
    /// <param name="b">The other path.</param>
    /// <returns>True when both lead to the same place.</returns>
    internal static bool Same(IWorktreeFiles files, string a, string b) =>
        string.Equals(WorktreeRoots.Normalize(a), WorktreeRoots.Normalize(b), StringComparison.Ordinal)
        || string.Equals(Of(files, a), Of(files, b), StringComparison.Ordinal);
}
