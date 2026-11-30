using System.Text;

namespace Aw.Meta.Core.Worktrees;

/// <summary>
/// Reads a value git printed C-quoted (quote.c's quote_c_style): a "..." string in which a double quote, a backslash, a control
/// character and, unless core.quotePath is false, every byte above 127 is an escape. "git worktree list --porcelain" prints a
/// lock reason this way; it prints a worktree path as it is.
/// </summary>
internal static class GitQuoted
{
    /// <summary>Decodes a quoted value: the escapes become bytes, and the bytes are read as UTF-8.</summary>
    /// <param name="value">The value as git printed it.</param>
    /// <returns>
    /// The decoded text; <paramref name="value"/> itself when it is not a well-formed quoted string. Octal bytes that are not valid
    /// UTF-8 decode to U+FFFD, the replacement character.
    /// </returns>
    internal static string Unquote(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length < 2 || value[0] != '"' || value[^1] != '"')
        {
            return value;
        }

        var inner = value.AsSpan(1, value.Length - 2);
        var bytes = new List<byte>(inner.Length);
        var index = 0;
        while (index < inner.Length)
        {
            var read = inner[index] == '\\' ? Escape(inner[(index + 1)..], bytes) : Plain(inner[index..], bytes);
            if (read == 0)
            {
                return value;
            }

            index += read;
        }

        return Encoding.UTF8.GetString([.. bytes]);
    }

    // One character git left as it is. Returns how many chars it took; 0 for a bare quote or half a surrogate pair.
    private static int Plain(ReadOnlySpan<char> text, List<byte> bytes)
    {
        if (text[0] == '"' || Rune.DecodeFromUtf16(text, out var rune, out var consumed) != System.Buffers.OperationStatus.Done)
        {
            return 0;
        }

        Span<byte> utf8 = stackalloc byte[4];
        bytes.AddRange(utf8[..rune.EncodeToUtf8(utf8)]);
        return consumed;
    }

    // The escape after a backslash. Returns how many chars it took with the backslash; 0 when it is none git writes.
    private static int Escape(ReadOnlySpan<char> afterBackslash, List<byte> bytes)
    {
        if (afterBackslash.IsEmpty)
        {
            return 0;
        }

        if (Named(afterBackslash[0]) is { } named)
        {
            bytes.Add(named);
            return 2;
        }

        // An octal byte is always three digits, the first 0 to 3.
        if (afterBackslash.Length < 3 || afterBackslash[0] is < '0' or > '3' || !IsOctal(afterBackslash[1]) || !IsOctal(afterBackslash[2]))
        {
            return 0;
        }

        bytes.Add((byte)(((afterBackslash[0] - '0') << 6) | ((afterBackslash[1] - '0') << 3) | (afterBackslash[2] - '0')));
        return 4;
    }

    private static bool IsOctal(char c) => c is >= '0' and <= '7';

    private static byte? Named(char c) => c switch
    {
        'a' => 0x07,
        'b' => 0x08,
        'f' => 0x0C,
        'n' => 0x0A,
        'r' => 0x0D,
        't' => 0x09,
        'v' => 0x0B,
        '"' => 0x22,
        '\\' => 0x5C,
        _ => null,
    };
}
