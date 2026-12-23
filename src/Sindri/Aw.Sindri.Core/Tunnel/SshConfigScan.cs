using System.Text;

namespace Aw.Sindri.Core.Tunnel;

/// <summary>What one ssh config file names (tunnel design 1).</summary>
/// <param name="Aliases">The Host names a person can pick: patterns with '*', '?' or '!' are left out.</param>
/// <param name="Includes">The Include paths as written, to read next.</param>
public sealed record SshConfigScan(IReadOnlyList<string> Aliases, IReadOnlyList<string> Includes)
{
    /// <summary>Reads one config file's text.</summary>
    /// <param name="text">The file's text.</param>
    /// <returns>Its aliases and includes, in file order.</returns>
    public static SshConfigScan Of(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var (aliases, includes) = (new List<string>(), new List<string>());
        foreach (var raw in text.Split('\n'))
        {
            var words = Words(raw);
            if (words.Count < 2)
            {
                continue;
            }

            if (string.Equals(words[0], "host", StringComparison.OrdinalIgnoreCase))
            {
                aliases.AddRange(words.Skip(1).Where(static w => w.IndexOfAny(['*', '?', '!']) < 0 && SshHost.Parse(w).IsSuccess));
            }
            else if (string.Equals(words[0], "include", StringComparison.OrdinalIgnoreCase))
            {
                includes.AddRange(words.Skip(1));
            }
        }

        return new SshConfigScan(aliases, includes);
    }

    // why: ssh_config(5): a keyword, then '=' or blanks, then arguments that may be double-quoted; '#' starts a comment line
    private static List<string> Words(string line)
    {
        var words = new List<string>();
        var text = line.Trim();
        var end = text.IndexOfAny([' ', '\t', '=']);
        if (end <= 0 || text[0] == '#')
        {
            return words;
        }

        words.Add(text[..end]);
        var rest = text[end..].TrimStart();
        Arguments(words, rest.StartsWith('=') ? rest[1..] : rest);
        return words;
    }

    private static void Arguments(List<string> words, string text)
    {
        var word = new StringBuilder();
        var (quoted, any) = (false, false);
        foreach (var c in text)
        {
            if (c == '"')
            {
                (quoted, any) = (!quoted, true);
            }
            else if (!quoted && c is ' ' or '\t')
            {
                Flush(words, word, ref any);
            }
            else
            {
                _ = word.Append(c);
                any = true;
            }
        }

        Flush(words, word, ref any);
    }

    private static void Flush(List<string> words, StringBuilder word, ref bool any)
    {
        if (any)
        {
            words.Add(word.ToString());
        }

        _ = word.Clear();
        any = false;
    }
}
