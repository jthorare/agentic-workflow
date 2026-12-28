using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Core.Remote;

/// <summary>
/// The two secrets of remote access (boards PR 13, D10): the pair code (128 random bits, Crockford base32, typed or scanned once) and the device token
/// (256 random bits, base64url). Both are high-entropy random values, so one SHA-256 is the stored form: there is nothing to brute-force that a slow hash would slow down.
/// </summary>
public static class RemoteSecrets
{
    /// <summary>How long a pair code pairs for.</summary>
    public static readonly TimeSpan CodeLife = TimeSpan.FromMinutes(5);

    /// <summary>How long a paired device may stay unused: after 30 days without a request its credential stops working and it has to pair again.</summary>
    public static readonly TimeSpan DeviceIdle = TimeSpan.FromDays(30);

    /// <summary>How long a socket ticket can be redeemed.</summary>
    public static readonly TimeSpan TicketLife = TimeSpan.FromSeconds(30);

    private const int CodeBytes = 16;
    private const int TokenBytes = 32;
    private const int CodeLength = 26;
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>A new pair code: 26 characters in groups, 'ABCDE-FGHJK-MNPQR-STVWX-YZ0123'.</summary>
    /// <param name="entropy">The randomness port.</param>
    /// <returns>The code as shown to the owner.</returns>
    public static string NewCode(IRemoteEntropy entropy)
    {
        ArgumentNullException.ThrowIfNull(entropy);
        var bytes = entropy.Bytes(CodeBytes);
        var text = new StringBuilder(CodeLength + 4);
        var (buffer, bits) = (0, 0);
        foreach (var b in bytes)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                Append(text, Alphabet[(buffer >> bits) & 31]);
                buffer &= (1 << bits) - 1;
            }
        }

        Append(text, Alphabet[(buffer << (5 - bits)) & 31]);   // 128 bits leave 3: the last character carries them
        return text.ToString();
    }

    /// <summary>A new device token: 43 base64url characters.</summary>
    /// <param name="entropy">The randomness port.</param>
    /// <returns>The token, shown to the device once.</returns>
    public static string NewToken(IRemoteEntropy entropy)
    {
        ArgumentNullException.ThrowIfNull(entropy);
        return Base64Url.EncodeToString(entropy.Bytes(TokenBytes));
    }

    /// <summary>A typed code as minted: upper case, no dashes or spaces, and the look-alikes O, I and L read as 0, 1 and 1.</summary>
    /// <param name="typed">What the person typed or the QR carried.</param>
    /// <returns>The 26 characters, or null when it can't be a code (so it is never hashed or counted as a guess at a different length).</returns>
    public static string? NormalizeCode(string? typed)
    {
        if (typed is null || typed.Length > 64)
        {
            return null;
        }

        var text = new StringBuilder(CodeLength);
        foreach (var c in typed)
        {
            var upper = char.ToUpperInvariant(c);
            var mapped = upper switch
            {
                '-' or ' ' => '\0',
                'O' => '0',
                'I' or 'L' => '1',
                _ => upper,
            };
            if (mapped == '\0')
            {
                continue;
            }

            if (!Alphabet.Contains(mapped, StringComparison.Ordinal))
            {
                return null;
            }

            _ = text.Append(mapped);
        }

        return text.Length == CodeLength ? text.ToString() : null;
    }

    /// <summary>The stored form of a code (normalized) or a token: lower-case hex SHA-256 of its UTF-8 bytes.</summary>
    /// <param name="secret">The code or token.</param>
    /// <returns>64 hex digits.</returns>
    public static string Hash(string secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
    }

    // why: groups of five read aloud and type well; the dashes are dropped again by NormalizeCode
    private static void Append(StringBuilder text, char c)
    {
        if (text.Length % 6 == 5 && text.Length < 24)
        {
            _ = text.Append('-');
        }

        _ = text.Append(c);
    }
}
