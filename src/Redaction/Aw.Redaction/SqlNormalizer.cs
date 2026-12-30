using System.Text;
using System.Text.RegularExpressions;

namespace Aw.Redaction;

/// <summary>Builds a SQL template for a saved record.</summary>
public static partial class SqlNormalizer
{
    private const int MaxLength = 512;

    /// <summary>Removes comments and replaces literals with question marks.</summary>
    /// <param name="sql">The SQL statement.</param>
    /// <returns>A single line of up to 512 characters.</returns>
    public static Cleaned Normalize(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        try
        {
            var clean = Redactor.Default.Scrub(Template(sql)).Text;
            if (clean.Length <= MaxLength)
            {
                return new Cleaned(clean);
            }

            var end = char.IsHighSurrogate(clean[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
            return new Cleaned(clean[..end]);
        }
        catch (RegexMatchTimeoutException)
        {
            return new Cleaned(ScrubResult.BlockedText);
        }
    }

    private static string Template(ReadOnlySpan<char> sql)
    {
        var result = new StringBuilder(sql.Length);
        var space = false;
        var unary = true;
        while (!sql.IsEmpty)
        {
            var skip = WhitespaceOrComment(sql);
            if (skip > 0)
            {
                space = result.Length > 0;
                sql = sql[skip..];
                continue;
            }

            if (space)
            {
                _ = result.Append(' ');
                space = false;
            }

            var (length, mask) = NextToken(sql, unary);
            var token = sql[..length];
            _ = result.Append(mask ? "?" : token);
            unary = !mask && IsOperator(token);
            sql = sql[length..];
        }

        return result.ToString();
    }

    private static int WhitespaceOrComment(ReadOnlySpan<char> sql)
    {
        if (char.IsWhiteSpace(sql[0]))
        {
            return 1;
        }

        if (sql.StartsWith("--", StringComparison.Ordinal))
        {
            var end = sql.IndexOfAny('\r', '\n');
            return end < 0 ? sql.Length : end;
        }

        if (!sql.StartsWith("/*", StringComparison.Ordinal))
        {
            return 0;
        }

        return BlockLength(sql);
    }

    private static int BlockLength(ReadOnlySpan<char> sql)
    {
        var depth = 1;
        for (var i = 2; i < sql.Length - 1; i++)
        {
            if (sql[i] == '/' && sql[i + 1] == '*')
            {
                depth++;
                i++;
            }
            else if (sql[i] == '*' && sql[i + 1] == '/')
            {
                if (--depth == 0)
                {
                    return i + 2;
                }

                i++;
            }
        }

        return sql.Length;
    }

    private static (int Length, bool Mask) NextToken(ReadOnlySpan<char> sql, bool unary)
    {
        if (sql[0] is '\'' or '"')
        {
            var length = QuotedLength(sql, escapes: false);
            return (length, sql[0] == '\'' || !IsQuotedName(sql[..length]));
        }

        if (sql.Length > 1 && sql[1] == '\'' && "eEnNxXbB".Contains(sql[0], StringComparison.Ordinal))
        {
            return (1 + QuotedLength(sql[1..], escapes: sql[0] is 'e' or 'E'), true);
        }

        if (sql[0] == '$')
        {
            return DollarToken(sql);
        }

        var literal = NumericOrUuid(sql, unary);
        return literal > 0 ? (literal, true) : (Math.Max(1, WordLength(sql)), false);
    }

    private static int NumericOrUuid(ReadOnlySpan<char> sql, bool unary)
    {
        if (EndsToken(sql, 36) && sql[8] == '-' && Guid.TryParseExact(sql[..36], "D", out _))
        {
            return 36;
        }

        if (EndsToken(sql, 32) && Guid.TryParseExact(sql[..32], "N", out _))
        {
            return 32;
        }

        var sign = unary && sql[0] is '+' or '-' ? 1 : 0;
        var matches = Number.EnumerateMatches(sql[sign..]);
        return matches.MoveNext() ? sign + matches.Current.Length : 0;
    }

    private static bool EndsToken(ReadOnlySpan<char> sql, int length) =>
        sql.Length == length || (sql.Length > length && !IsWordCharacter(sql[length]));

    private static int QuotedLength(ReadOnlySpan<char> sql, bool escapes)
    {
        for (var i = 1; i < sql.Length; i++)
        {
            if (escapes && sql[i] == '\\')
            {
                i++;
            }
            else if (sql[i] == sql[0])
            {
                if (i + 1 == sql.Length || sql[i + 1] != sql[0])
                {
                    return i + 1;
                }

                i++;
            }
        }

        return sql.Length;
    }

    private static bool IsQuotedName(ReadOnlySpan<char> token) =>
        token.Length is >= 3 and <= 66 && token[^1] == '"' && !char.IsAsciiDigit(token[1])
        && WordLength(token[1..^1]) == token.Length - 2 && !Guid.TryParseExact(token[1..^1], "N", out _);

    private static (int Length, bool Mask) DollarToken(ReadOnlySpan<char> sql)
    {
        var tag = WordLength(sql[1..]) + 1;
        if (tag == sql.Length || sql[tag] != '$')
        {
            return (tag, false);
        }

        var delimiter = sql[..(tag + 1)];
        var close = sql[delimiter.Length..].IndexOf(delimiter, StringComparison.Ordinal);
        return (close < 0 ? sql.Length : close + (2 * delimiter.Length), true);
    }

    private static bool IsWordCharacter(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static int WordLength(ReadOnlySpan<char> sql)
    {
        var i = 0;
        while (i < sql.Length && IsWordCharacter(sql[i]))
        {
            i++;
        }

        return i;
    }

    private static bool IsOperator(ReadOnlySpan<char> token) =>
        (token.Length == 1 && "(,=<>+-*/%|&^".Contains(token[0], StringComparison.Ordinal))
        || token.Equals("SELECT", StringComparison.OrdinalIgnoreCase)
        || token.Equals("LIMIT", StringComparison.OrdinalIgnoreCase)
        || token.Equals("OFFSET", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\A(?:0[xX][a-fA-F0-9_]+|0[bB][01_]+|(?:[0-9][0-9_]*(?:\.[0-9_]*)?|\.[0-9][0-9_]*)(?:[eE][+-]?[0-9][0-9_]*)?)",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Number { get; }
}
