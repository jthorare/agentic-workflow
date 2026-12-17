using System.Globalization;
using Aw.Kernel;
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

    /// <summary>The one worktree a path names. The tree git lists under the same text wins; only when none is, the one the links lead to. git can list a tree whose directory was replaced by a link to another tree, so both could lead to one place.</summary>
    /// <param name="files">Follows the links.</param>
    /// <param name="entries">The worktrees git lists.</param>
    /// <param name="path">The path as given.</param>
    /// <returns>The worktree, null when the path names none, or AW-META-001 when its links lead to more than one.</returns>
    internal static Result<WorktreeEntry?> Find(IWorktreeFiles files, IReadOnlyList<WorktreeEntry> entries, string path)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var named = WorktreeRoots.Normalize(path);
        if (entries.FirstOrDefault(e => string.Equals(WorktreeRoots.Normalize(e.Path), named, StringComparison.Ordinal)) is { } listed)
        {
            return listed;
        }

        var physical = Of(files, path);
        var led = entries.Where(e => string.Equals(Of(files, e.Path), physical, StringComparison.Ordinal)).ToList();
        return led.Count switch
        {
            0 => Results.Success<WorktreeEntry?>(value: null),
            1 => led[0],
            _ => MetaErrors.Invalid.With(string.Create(CultureInfo.InvariantCulture, $"{path} leads to {led.Count} worktrees ({string.Join(", ", led.Select(static e => e.Path))}): name one as git lists it")),
        };
    }
}
