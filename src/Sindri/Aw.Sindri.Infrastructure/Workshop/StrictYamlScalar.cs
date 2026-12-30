using System.Globalization;
using System.Text;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Scalar, key, quote, and comment helpers for <see cref="StrictYamlReader"/> and <see cref="StrictYamlFlow"/>.</summary>
internal static class StrictYamlScalar
{
    private static readonly Dictionary<char, char> _escapes = new()
    {
        ['"'] = '"',
        ['\\'] = '\\',
        ['/'] = '/',
        ['n'] = '\n',
        ['r'] = '\r',
        ['t'] = '\t',
        ['0'] = '\0',
    };

    /// <summary>Checks whether an unquoted token begins with a refused YAML feature.</summary>
    internal static StrictYamlError? RefusedPrefix(string text, int line) => text.Length == 0 ? null : text[0] switch
    {
        '&' => new StrictYamlError(line, "YAML anchors (&) are not supported"),
        '*' => new StrictYamlError(line, "YAML aliases (*) are not supported"),
        '!' => new StrictYamlError(line, "YAML tags (!) are not supported"),
        '|' or '>' => new StrictYamlError(line, "YAML block scalars (| or >) are not supported"),
        _ => null,
    };

    /// <summary>Parses a standalone scalar value on a line (quoted or unquoted, with optional inline comment).</summary>
    internal static (string? Value, StrictYamlError? Error) ParseScalar(string raw, int line)
    {
        var trimmed = raw.TrimStart(' ');
        if (trimmed.Length == 0)
        {
            return (string.Empty, null);
        }

        if (trimmed[0] is '"' or '\'')
        {
            return ParseQuotedLine(trimmed, line);
        }

        if (RefusedPrefix(trimmed, line) is { } refused)
        {
            return (null, refused);
        }

        var unquoted = StripInlineComment(trimmed);
        return unquoted.Contains('\t', StringComparison.Ordinal)
            ? (null, new StrictYamlError(line, "tabs are not allowed"))
            : (unquoted, null);
    }

    /// <summary>Parses a mapping key (quoted or unquoted).</summary>
    internal static (string? Key, StrictYamlError? Error) ParseKey(string raw, int line)
    {
        var trimmed = raw.Trim();
        if (trimmed.Length == 0)
        {
            return (null, new StrictYamlError(line, "mapping key is empty"));
        }

        if (trimmed.Contains('\t', StringComparison.Ordinal) && !IsQuote(trimmed[0]))
        {
            return (null, new StrictYamlError(line, "tabs are not allowed"));
        }

        return ParseScalar(trimmed, line);
    }

    /// <summary>Finds the index of the mapping colon separator (':' followed by space or end-of-line) outside quotes, or -1.</summary>
    internal static int FindMappingColon(string text)
    {
        var quote = '\0';
        for (var i = 0; i < text.Length; i++)
        {
            if (quote != '\0')
            {
                AdvanceQuote(text, ref i, ref quote);
                continue;
            }

            if (i == 0 && IsQuote(text[i]))
            {
                quote = text[i];
                continue;
            }

            if (IsCommentStart(text, i))
            {
                return -1;
            }

            if (IsMappingColon(text, i))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Reads a single- or double-quoted string starting at <paramref name="start"/>.</summary>
    internal static (string? Value, int Next, StrictYamlError? Error) ReadQuoted(string text, int start, int line) =>
        text[start] == '\'' ? ReadSingleQuoted(text, start, line) : ReadDoubleQuoted(text, start, line);

    /// <summary>Strips a trailing '#' comment preceded by a space, outside quotes, and trims trailing spaces.</summary>
    internal static string StripInlineComment(string text)
    {
        var quote = '\0';
        for (var i = 0; i < text.Length; i++)
        {
            if (quote != '\0')
            {
                AdvanceQuote(text, ref i, ref quote);
                continue;
            }

            if (IsQuote(text[i]))
            {
                quote = text[i];
                continue;
            }

            if (IsCommentStart(text, i))
            {
                return text[..i].TrimEnd(' ');
            }
        }

        return text.TrimEnd(' ');
    }

    private static bool IsQuote(char ch) => ch is '"' or '\'';

    private static bool IsCommentStart(string text, int i) => text[i] == '#' && (i == 0 || text[i - 1] == ' ');

    private static bool IsMappingColon(string text, int i) => text[i] == ':' && (i + 1 == text.Length || text[i + 1] == ' ');

    private static void AdvanceQuote(string text, ref int index, ref char quote)
    {
        var ch = text[index];
        if (quote == '"' && ch == '\\')
        {
            index++;
        }
        else if (ch == quote)
        {
            quote = '\0';
        }
    }

    private static (string? Value, StrictYamlError? Error) ParseQuotedLine(string trimmed, int line)
    {
        var (value, next, error) = ReadQuoted(trimmed, 0, line);
        if (error is not null)
        {
            return (null, error);
        }

        var rest = trimmed[next..].TrimStart(' ');
        if (rest.Length == 0 || rest[0] == '#')
        {
            return (value, null);
        }

        return rest.Contains('\t', StringComparison.Ordinal)
            ? (null, new StrictYamlError(line, "tabs are not allowed"))
            : (null, new StrictYamlError(line, "unexpected text after closing quote"));
    }

    private static (string? Value, int Next, StrictYamlError? Error) ReadSingleQuoted(string text, int start, int line)
    {
        var sb = new StringBuilder();
        for (var i = start + 1; i < text.Length; i++)
        {
            if (text[i] != '\'')
            {
                _ = sb.Append(text[i]);
                continue;
            }

            if (i + 1 < text.Length && text[i + 1] == '\'')
            {
                _ = sb.Append('\'');
                i++;
                continue;
            }

            return (sb.ToString(), i + 1, null);
        }

        return (null, text.Length, new StrictYamlError(line, "unterminated single-quoted string"));
    }

    private static (string? Value, int Next, StrictYamlError? Error) ReadDoubleQuoted(string text, int start, int line)
    {
        var sb = new StringBuilder();
        for (var i = start + 1; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '"')
            {
                return (sb.ToString(), i + 1, null);
            }

            if (ch != '\\')
            {
                _ = sb.Append(ch);
                continue;
            }

            if (DecodeEscape(text, ref i, line, sb) is { } escape)
            {
                return (null, text.Length, escape);
            }
        }

        return (null, text.Length, new StrictYamlError(line, "unterminated double-quoted string"));
    }

    private static StrictYamlError? DecodeEscape(string text, ref int index, int line, StringBuilder sb)
    {
        if (++index >= text.Length)
        {
            return new StrictYamlError(line, "unterminated escape sequence");
        }

        var ch = text[index];
        if (_escapes.TryGetValue(ch, out var mapped))
        {
            _ = sb.Append(mapped);
            return null;
        }

        return ch == 'u'
            ? DecodeUnicode(text, ref index, line, sb)
            : new StrictYamlError(line, $"unsupported escape '\\{ch}'");
    }

    private static StrictYamlError? DecodeUnicode(string text, ref int index, int line, StringBuilder sb)
    {
        if (index + 4 >= text.Length || !int.TryParse(text.AsSpan(index + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
        {
            return new StrictYamlError(line, "invalid \\u escape sequence");
        }

        _ = sb.Append((char)code);
        index += 4;
        return null;
    }
}
