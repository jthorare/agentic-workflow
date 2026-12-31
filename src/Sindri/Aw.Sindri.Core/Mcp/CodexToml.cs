namespace Aw.Sindri.Core.Mcp;

/// <summary>Line parsing shared by Codex registration, scope checks and sandbox host extraction.</summary>
public static class CodexToml
{
    /// <summary>Removes a comment outside a basic or literal string, preserving whitespace.</summary>
    /// <param name="line">One line from a Codex TOML file.</param>
    /// <returns>The text before the comment, or the whole line when it has none.</returns>
    public static string Uncommented(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var quote = '\0';
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quote == '\0' && c == '#')
            {
                return line[..i];
            }

            if (quote == '"' && c == '\\' && i + 1 < line.Length)
            {
                i++;
                continue;
            }

            quote = quote == '\0' && c is '"' or '\'' ? c : quote == c ? '\0' : quote;
        }

        return line;
    }
}
