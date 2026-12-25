using System.Buffers;
using System.Security.Cryptography;
using System.Text;

namespace Aw.Context.Core.Graph;

/// <summary>The short content ids of the map. A replay makes hundreds of thousands of them (#5929), so only the id itself is allocated.</summary>
internal static class ContentId
{
    private const int HashBytes = 8;

    /// <summary><paramref name="prefix"/> and the first 16 hex digits of the SHA-256 of <paramref name="text"/> as UTF-8.</summary>
    internal static string Of(string prefix, ReadOnlySpan<char> text)
    {
        var bytes = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetMaxByteCount(text.Length));
        try
        {
            Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
            _ = SHA256.HashData(bytes.AsSpan(0, Encoding.UTF8.GetBytes(text, bytes)), hash);
            Span<char> id = stackalloc char[32];
            prefix.CopyTo(id);
            _ = Convert.TryToHexStringLower(hash[..HashBytes], id[prefix.Length..], out var hex);
            return new string(id[..(prefix.Length + hex)]);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }
}
