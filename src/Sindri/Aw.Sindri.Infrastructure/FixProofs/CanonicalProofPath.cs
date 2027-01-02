using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>Finds a file under a folder Sindri owns, and refuses every spelling or link that could lead out of it.</summary>
internal static class CanonicalProofPath
{
    /// <summary>The file's full path, when it is an ordinary file under the folder.</summary>
    /// <param name="root">The folder.</param>
    /// <param name="relative">The file, as a path under the folder.</param>
    /// <returns>The path, or SND-PROOF-007. Nothing is opened.</returns>
    internal static Result<string> Find(string root, string relative)
    {
        if (!Plain(relative))
        {
            return Refused();
        }

        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var path = folder;
        if (Linked(folder))
        {
            return Refused();
        }

        foreach (var part in relative.Split('/'))
        {
            path = Path.Combine(path, part);
            if (Linked(path))
            {
                return Refused();
            }
        }

        // why the separator: '/proofs-evil' starts with '/proofs' and is not in it
        return path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal) && File.Exists(path) ? path : Refused();
    }

    /// <summary>Reads a file found by <see cref="Find"/>, when it is no larger than the limit.</summary>
    /// <param name="root">The folder.</param>
    /// <param name="relative">The file, as a path under the folder.</param>
    /// <param name="limit">The most bytes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The bytes, or SND-PROOF-007.</returns>
    internal static async ValueTask<Result<byte[]>> Read(string root, string relative, int limit, CancellationToken cancellationToken)
    {
        var path = Find(root, relative);
        if (path.IsError)
        {
            return path.Error;
        }

        // why: the last part of the path may have become a link, or a pipe that never ends, since it was looked at
        using var handle = Libc.OpenWithoutFollowing(path.Value);
        var stream = new FileStream(handle, FileAccess.Read);
        await using var lifetime = stream.ConfigureAwait(false);
        if (!stream.CanSeek)
        {
            return Refused();
        }

        if (stream.Length <= 0 || stream.Length > limit)
        {
            return SindriErrors.ProofHeadMismatch.With("The proof's file is empty or too large, so it was not read");
        }

        var bytes = new byte[stream.Length];
        await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        return bytes;
    }

    private static bool Plain(string relative) =>
        !string.IsNullOrWhiteSpace(relative) && !relative.AsSpan().ContainsAny(['\0', '\\', ':', '~'])
        && Array.TrueForAll(relative.Split('/'), static part => part.Length > 0 && part is not ("." or ".."));

    // a link, or nothing at all
    private static bool Linked(string path) => !Path.Exists(path) || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

    // why no path: it may be an attacker's text, and the caller logs the refusal
    private static Error Refused() =>
        SindriErrors.ProofHeadMismatch.With("The proof's file is missing, is a link or is outside Sindri's folder, so it was not read");
}
