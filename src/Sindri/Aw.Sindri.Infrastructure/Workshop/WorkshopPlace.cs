using Aw.Sindri.Infrastructure.Locks;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Where a path of a worktree really is, and its bytes. The workshop file, a step's folder and its settings file all go through here.</summary>
internal static class WorkshopPlace
{
    /// <summary>The most a file may hold.</summary>
    internal const int MaxBytes = 64 * 1024;

    /// <summary>The real place of a path, or null when that is outside the worktree or can't be found out. A part that isn't there yet counts as written.</summary>
    /// <param name="root">The worktree, with links resolved.</param>
    /// <param name="path">The path as the workshop file writes it.</param>
    /// <returns>The real place, or null.</returns>
    internal static string? Of(string root, string path) =>
        RealPath.Of(Path.Combine(root, path)) is { } real && (string.Equals(real, root, StringComparison.Ordinal) || real.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal)) ? real : null;

    /// <summary>Reads a plain file without waiting, at most one byte more than fits: a longer answer than <see cref="MaxBytes"/> means it is too large.</summary>
    /// <param name="file">Its real place.</param>
    /// <returns>The bytes; none for an empty file or one that isn't plain.</returns>
    /// <exception cref="IOException">It can't be read.</exception>
    internal static byte[] Bytes(string file)
    {
        using var handle = Libc.OpenWithoutWaiting(file);
        if (RandomAccess.GetLength(handle) == 0)
        {
            return [];
        }

        var bytes = new byte[MaxBytes + 1];
        var count = 0;
        while (count < bytes.Length && RandomAccess.Read(handle, bytes.AsSpan(count), count) is > 0 and var more)
        {
            count += more;
        }

        return bytes[..count];
    }
}
