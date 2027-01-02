using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>The pictures of a proof on disk.</summary>
internal static class ProofPng
{
    private const int Limit = 5 * 1024 * 1024;

    private static readonly byte[] _start = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The file of one screen's picture.</summary>
    /// <param name="side">The commit.</param>
    /// <param name="key">The screen's name, already checked.</param>
    /// <returns>The file's name.</returns>
    internal static string NameOf(ProofSide side, string key) => $"visual-{key}-{(side == ProofSide.Old ? "before" : "after")}.png";

    /// <summary>Whether the bytes are a PNG of at most 5 MiB.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>True when they are.</returns>
    internal static bool IsPicture(ReadOnlySpan<byte> bytes) => bytes.Length <= Limit && bytes.StartsWith(_start);

    /// <summary>Reads a picture.</summary>
    /// <param name="folder">Its folder.</param>
    /// <param name="file">Its name.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The PNG, or null when there is none.</returns>
    internal static async ValueTask<ReadOnlyMemory<byte>?> Read(string folder, string file, CancellationToken cancellationToken)
    {
        var read = await CanonicalProofPath.Read(folder, file, Limit, cancellationToken).ConfigureAwait(false);
        return read.IsSuccess && IsPicture(read.Value) ? read.Value : default(ReadOnlyMemory<byte>?);   // why default: a bare null turns into an empty picture
    }
}
