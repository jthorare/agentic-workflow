using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Core.Text;

/// <summary>Lowercase hex SHA-256 digests of UTF-8 text shared across Sindri features.</summary>
public static class TextDigests
{
    /// <summary>Computes the 64-character lowercase hex SHA-256 digest of <paramref name="text"/>.</summary>
    /// <param name="text">The UTF-8 text to hash.</param>
    /// <returns>The lowercase hex digest.</returns>
    public static string Sha256Hex(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
