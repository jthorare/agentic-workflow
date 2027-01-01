using Aw.Sindri.Infrastructure.Locks;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Reads the files of one checkout for a draft. A path that leads out of the checkout, a file over 1 MB and a file that can't be read count as not there.</summary>
/// <param name="root">The checkout, with its links resolved.</param>
internal sealed class RepoFolder(string root)
{
    private const int MaxBytes = 1024 * 1024;

    internal string Root { get; } = root;

    /// <summary>True when the file is there and lies inside the checkout. It is not opened.</summary>
    /// <param name="relative">The path from the checkout.</param>
    internal bool Has(string relative) => Place(relative) is { } file && File.Exists(file);

    /// <summary>A settings file a step may name: there, inside the checkout, and one Sindri reads when it starts the app.</summary>
    /// <param name="relative">The path from the checkout.</param>
    internal string? Settings(string relative) => Has(relative) && !WorkshopSettings.Read(Root, relative).IsError ? relative : null;

    /// <summary>The bytes of a file, or null.</summary>
    /// <param name="relative">The path from the checkout.</param>
    internal byte[]? Read(string relative)
    {
        if (Place(relative) is not { } file || !File.Exists(file))
        {
            return null;
        }

        try
        {
            using var handle = Libc.OpenWithoutWaiting(file);
            var length = RandomAccess.GetLength(handle);
            if (length is 0 or > MaxBytes)
            {
                return null;
            }

            var bytes = new byte[length];
            var count = 0;
            while (count < bytes.Length && RandomAccess.Read(handle, bytes.AsSpan(count), count) is > 0 and var more)
            {
                count += more;
            }

            return bytes[..count];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The folders right in a folder, by name; a link is no folder here.</summary>
    /// <param name="relative">The folder, "" for the checkout.</param>
    internal IReadOnlyList<string> Folders(string relative) =>
        [.. Entries(relative, static at => Directory.EnumerateDirectories(at).Where(static d => new DirectoryInfo(d).LinkTarget is null))];

    /// <summary>The files right in a folder, by name.</summary>
    /// <param name="relative">The folder, "" for the checkout.</param>
    internal IReadOnlyList<string> Files(string relative) => [.. Entries(relative, Directory.EnumerateFiles)];

    internal static string Under(string folder, string name) => folder.Length == 0 ? name : folder + "/" + name;

    private IEnumerable<string> Entries(string relative, Func<string, IEnumerable<string>> list)
    {
        try
        {
            return Place(relative) is { } at && Directory.Exists(at) ? [.. list(at).Select(static p => Path.GetFileName(p)).Order(StringComparer.Ordinal)] : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private string? Place(string relative) =>
        !relative.Contains('\0', StringComparison.Ordinal) && RealPath.Of(Path.Combine(Root, relative)) is { } real && (string.Equals(real, Root, StringComparison.Ordinal) || real.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal)) ? real : null;
}
