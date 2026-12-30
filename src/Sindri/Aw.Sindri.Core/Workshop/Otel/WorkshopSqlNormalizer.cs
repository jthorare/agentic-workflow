using System.Text;

namespace Aw.Sindri.Core.Workshop.Otel;

/// <summary>
/// Pre-ring SQL literal normalizer: replaces single-quoted string literals, dollar-quoted strings,
/// numeric literals, hex literals, and UUID literals with '?' before any span enters the ring buffer.
/// </summary>
public static class WorkshopSqlNormalizer
{
    /// <summary>Normalizes all literal values in <paramref name="sql"/> to '?'.</summary>
    /// <param name="sql">The raw SQL query text.</param>
    /// <returns>The literal-scrubbed SQL text, or empty string when <paramref name="sql"/> is blank.</returns>
    public static string Normalize(string? sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
        {
            return string.Empty;
        }

        var output = new StringBuilder(sql.Length);
        var i = 0;
        while (i < sql.Length)
        {
            i = Step(sql, i, output);
        }

        return output.ToString().Trim();
    }

    private static int Step(string sql, int index, StringBuilder output)
    {
        var ch = sql[index];
        if (char.IsWhiteSpace(ch))
        {
            return SkipWhitespace(sql, index, output);
        }

        if (ch is '"' or '`')
        {
            return CopyQuotedIdentifier(sql, index, ch, output);
        }

        if (SqlLiteralScanner.TryConsumeLiteral(sql, index, out var next))
        {
            _ = output.Append('?');
            return next;
        }

        _ = output.Append(ch);
        return index + 1;
    }

    private static int SkipWhitespace(string sql, int index, StringBuilder output)
    {
        if (output.Length > 0 && output[^1] != ' ')
        {
            _ = output.Append(' ');
        }

        while (index < sql.Length && char.IsWhiteSpace(sql[index]))
        {
            index++;
        }

        return index;
    }

    private static int CopyQuotedIdentifier(string sql, int index, char quote, StringBuilder output)
    {
        _ = output.Append(quote);
        index++;
        while (index < sql.Length)
        {
            var ch = sql[index];
            _ = output.Append(ch);
            index++;
            if (ch != quote)
            {
                continue;
            }

            if (index < sql.Length && sql[index] == quote)
            {
                _ = output.Append(quote);
                index++;
                continue;
            }

            break;
        }

        return index;
    }
}
