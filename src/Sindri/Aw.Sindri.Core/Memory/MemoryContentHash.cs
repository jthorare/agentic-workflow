using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Core.Memory;

/// <summary>The exact-duplicate key of a fact's text: SHA-256 of the text with line endings as LF and the ends trimmed.</summary>
public static class MemoryContentHash
{
    /// <summary>Hashes a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>64 lowercase hex characters.</returns>
    public static string Of(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var normal = text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normal)));
    }
}
