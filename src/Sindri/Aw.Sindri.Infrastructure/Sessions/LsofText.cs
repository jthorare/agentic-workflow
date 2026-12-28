using System.Globalization;
using System.Text;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>Reads back the escapes of a name lsof printed under LC_ALL=C: '\xc3' for a byte that is no ASCII, '\\' for a backslash, '\t' and its like for a control character. '^A' and '^[' stand for control characters too, but a name may hold those two characters itself, so such a name can't be read.</summary>
internal static class LsofText
{
    // the letter after the backslash, and at the same place the character it stands for
    private const string Named = "\\tnrbf";
    private const string Meant = "\\\t\n\r\b\f";

    /// <summary>The name as it is on disk.</summary>
    /// <param name="printed">The field as lsof printed it.</param>
    /// <returns>The name, or null when it may hold a control character written with '^'.</returns>
    internal static string? Decode(string printed)
    {
        if (printed.Zip(printed.Skip(1)).Any(static pair => pair.First == '^' && pair.Second is >= '?' and <= '_'))
        {
            return null;
        }

        var raw = Encoding.UTF8.GetBytes(printed);
        var plain = new byte[raw.Length];
        var length = 0;
        var at = 0;
        while (at < raw.Length)
        {
            var (value, used) = Next(raw.AsSpan(at));
            plain[length++] = value;
            at += used;
        }

        return Encoding.UTF8.GetString(plain, 0, length);
    }

    private static (byte Value, int Used) Next(ReadOnlySpan<byte> rest)
    {
        if (rest.Length < 2 || rest[0] != (byte)'\\')
        {
            return (rest[0], 1);
        }

        if (rest.Length >= 4 && rest[1] == (byte)'x' && byte.TryParse(rest.Slice(2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex))
        {
            return (hex, 4);
        }

        var named = Named.IndexOf((char)rest[1], StringComparison.Ordinal);
        return named < 0 ? (rest[0], 1) : ((byte)Meant[named], 2);
    }
}
