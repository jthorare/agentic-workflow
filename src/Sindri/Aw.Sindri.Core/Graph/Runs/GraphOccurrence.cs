using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Core.Graph.Runs;

/// <summary>
/// Turns a deterministic dedupe or delivery key into a 9-digit workflow run occurrence (<c language="text">100,000,000..999,999,998</c>).
/// Keeps hash-derived live run occurrences above manual runs (<c language="text">1..N</c>) and strictly below test-run occurrences (<c language="text">&gt;= 1,000,000,000</c>), matching <see cref="Ids.WorkflowRunId"/>.
/// </summary>
public static class GraphOccurrence
{
    /// <summary>The smallest hash-derived live run occurrence.</summary>
    public const int Floor = 100_000_000;

    private const uint Span = 899_999_999;

    /// <summary>Hashes <paramref name="key"/> (SHA-256, first 4 bytes) into the live occurrence range <c language="text">100,000,000..999,999,998</c>.</summary>
    /// <param name="key">The delivery or transition dedupe key.</param>
    /// <returns>A deterministic 9-digit occurrence number.</returns>
    public static int Of(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        var number = BitConverter.ToUInt32(hash, 0);
        return checked((int)(Floor + (number % Span)));
    }
}
