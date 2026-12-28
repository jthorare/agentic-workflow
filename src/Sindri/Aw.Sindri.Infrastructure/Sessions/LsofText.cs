using System.Globalization;
using System.Text;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// Reads back the escapes of a name lsof printed under LC_ALL=C: '\xc3' for a byte that is no ASCII, '\\' for a backslash, '\t' and its like for a control character. Other control
/// characters it prints as '^A', which a name can also hold as two real characters. A name that can't be read back for sure is no name: a wrong path would read as "nobody works there".
/// </summary>
internal static class LsofText
{
    // the letter after the backslash, and at the same place the character it stands for
    private const string Named = "\\tnrbf";
    private const string Meant = "\\\t\n\r\b\f";

    private static readonly UTF8Encoding _strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>The name as it is on disk.</summary>
    /// <param name="printed">The field as lsof printed it.</param>
    /// <returns>The name, or null when it has an unknown escape, bytes that are no UTF-8, or '^' before '@' to '_'.</returns>
    internal static string? Decode(string printed)
    {
        var raw = Encoding.UTF8.GetBytes(printed);
        var plain = new byte[raw.Length];
        var length = 0;
        var at = 0;
        while (at < raw.Length)
        {
            if (Next(raw.AsSpan(at)) is not var (value, used))
            {
                return null;
            }

            plain[length++] = value;
            at += used;
        }

        try
        {
            return _strict.GetString(plain, 0, length);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private static (byte Value, int Used)? Next(ReadOnlySpan<byte> rest)
    {
        if (rest is [(byte)'^', >= (byte)'@' and <= (byte)'_', ..])
        {
            return null;
        }

        return rest[0] == (byte)'\\' ? Escape(rest) : (rest[0], 1);
    }

    private static (byte Value, int Used)? Escape(ReadOnlySpan<byte> rest)
    {
        if (rest.Length >= 4 && rest[1] == (byte)'x' && byte.TryParse(rest.Slice(2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex))
        {
            return (hex, 4);
        }

        var named = rest.Length < 2 ? -1 : Named.IndexOf((char)rest[1], StringComparison.Ordinal);
        return named < 0 ? null : ((byte)Meant[named], 2);
    }
}
