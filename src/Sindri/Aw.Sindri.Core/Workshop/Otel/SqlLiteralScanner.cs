namespace Aw.Sindri.Core.Workshop.Otel;

/// <summary>Token-boundary literal scanners backing <see cref="WorkshopSqlNormalizer"/>.</summary>
internal static class SqlLiteralScanner
{
    private const int UuidLength = 36;

    internal static bool TryConsumeLiteral(string sql, int index, out int next)
    {
        if (sql[index] == '\'')
        {
            next = ConsumeSingleQuoted(sql, index + 1, allowBackslashEscape: false);
            return true;
        }

        if (index > 0 && IsIdentifierChar(sql[index - 1]))
        {
            next = index;
            return false;
        }

        if (TryConsumeDollarQuoted(sql, index, out next))
        {
            return true;
        }

        return TryConsumeBoundaryLiteral(sql, index, out next);
    }

    private static bool TryConsumeBoundaryLiteral(string sql, int index, out int next)
    {
        if (IsPrefixedString(sql, index))
        {
            var escape = sql[index] is 'E' or 'e';
            next = ConsumeSingleQuoted(sql, index + 2, escape);
            return true;
        }

        if (IsUuidAt(sql, index))
        {
            next = index + UuidLength;
            return true;
        }

        return TryConsumeHexLiteral(sql, index, out next) || TryConsumeNumberLiteral(sql, index, out next);
    }

    private static int ConsumeSingleQuoted(string sql, int index, bool allowBackslashEscape)
    {
        while (index < sql.Length)
        {
            var ch = sql[index];
            if (allowBackslashEscape && ch == '\\' && index + 1 < sql.Length)
            {
                index += 2;
                continue;
            }

            if (ch == '\'')
            {
                if (index + 1 < sql.Length && sql[index + 1] == '\'')
                {
                    index += 2;
                    continue;
                }

                return index + 1;
            }

            index++;
        }

        return sql.Length;
    }

    private static bool TryConsumeDollarQuoted(string sql, int index, out int next)
    {
        next = index;
        if (sql[index] != '$')
        {
            return false;
        }

        var tagEnd = FindDollarTagEnd(sql, index);
        if (tagEnd < 0)
        {
            return false;
        }

        var tag = sql.AsSpan(index, tagEnd - index + 1);
        var searchStart = tagEnd + 1;
        var closeOffset = sql.AsSpan(searchStart).IndexOf(tag, StringComparison.Ordinal);
        next = closeOffset < 0 ? sql.Length : searchStart + closeOffset + tag.Length;
        return true;
    }

    private static int FindDollarTagEnd(string sql, int index)
    {
        var pos = index + 1;
        if (pos >= sql.Length)
        {
            return -1;
        }

        if (sql[pos] == '$')
        {
            return pos;
        }

        if (!IsDollarTagStart(sql[pos]))
        {
            return -1;
        }

        pos++;
        while (pos < sql.Length && IsDollarTagPart(sql[pos]))
        {
            pos++;
        }

        return pos < sql.Length && sql[pos] == '$' ? pos : -1;
    }

    private static bool IsPrefixedString(string sql, int index) =>
        index + 1 < sql.Length
        && sql[index + 1] == '\''
        && char.ToUpperInvariant(sql[index]) is 'E' or 'X' or 'N' or 'B';

    private static bool IsUuidAt(string sql, int index)
    {
        if (index + UuidLength > sql.Length)
        {
            return false;
        }

        if (index + UuidLength < sql.Length && IsIdentifierChar(sql[index + UuidLength]))
        {
            return false;
        }

        for (var offset = 0; offset < UuidLength; offset++)
        {
            var ch = sql[index + offset];
            if (IsUuidDash(offset) ? ch != '-' : !char.IsAsciiHexDigit(ch))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryConsumeHexLiteral(string sql, int index, out int next)
    {
        next = index;
        if (index + 2 >= sql.Length || sql[index] != '0' || sql[index + 1] is not ('x' or 'X') || !char.IsAsciiHexDigit(sql[index + 2]))
        {
            return false;
        }

        var pos = index + 3;
        while (pos < sql.Length && char.IsAsciiHexDigit(sql[pos]))
        {
            pos++;
        }

        next = pos;
        return true;
    }

    private static bool TryConsumeNumberLiteral(string sql, int index, out int next)
    {
        next = index;
        var pos = index;
        if (char.IsAsciiDigit(sql[pos]))
        {
            pos = ConsumeDigits(sql, pos);
            if (pos < sql.Length && sql[pos] == '.')
            {
                pos = ConsumeDigits(sql, pos + 1);
            }
        }
        else if (sql[pos] == '.' && pos + 1 < sql.Length && char.IsAsciiDigit(sql[pos + 1]))
        {
            pos = ConsumeDigits(sql, pos + 1);
        }
        else
        {
            return false;
        }

        next = ConsumeExponent(sql, pos);
        return true;
    }

    private static int ConsumeDigits(string sql, int pos)
    {
        while (pos < sql.Length && char.IsAsciiDigit(sql[pos]))
        {
            pos++;
        }

        return pos;
    }

    private static int ConsumeExponent(string sql, int pos)
    {
        if (pos >= sql.Length || sql[pos] is not ('e' or 'E'))
        {
            return pos;
        }

        var exp = pos + 1;
        if (exp < sql.Length && sql[exp] is '+' or '-')
        {
            exp++;
        }

        return exp < sql.Length && char.IsAsciiDigit(sql[exp]) ? ConsumeDigits(sql, exp) : pos;
    }

    private static bool IsUuidDash(int offset) => offset is 8 or 13 or 18 or 23;

    private static bool IsIdentifierChar(char ch) => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '$';

    private static bool IsDollarTagStart(char ch) => char.IsAsciiLetter(ch) || ch == '_';

    private static bool IsDollarTagPart(char ch) => char.IsAsciiLetterOrDigit(ch) || ch == '_';
}
