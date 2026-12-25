namespace Aw.Sindri.Core.PublicText;

/// <summary>What main already publishes: its words (rule 5) and what rule 3's patterns find there.</summary>
public sealed class PublicCorpus
{
    private readonly HashSet<string> _words = new(StringComparer.Ordinal);
    private readonly HashSet<string> _matches = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _prefixes = new(StringComparer.Ordinal);

    /// <summary>Reads the lines of every text file on main, and its file names.</summary>
    /// <param name="lines">The lines.</param>
    /// <returns>The corpus.</returns>
    public static PublicCorpus From(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var corpus = new PublicCorpus();
        foreach (var line in lines)
        {
            corpus._words.UnionWith(PublicWords.Of(line));
            foreach (var (what, value) in PublicPatterns.In(line))
            {
                _ = corpus._matches.Add(value);
                if (string.Equals(what, PublicPatterns.TicketKey, StringComparison.Ordinal))
                {
                    _ = corpus._prefixes.Add(PublicPatterns.Prefix(value));
                }
            }
        }

        return corpus;
    }

    internal bool Has(string word) => _words.Contains(word);

    internal bool Publishes(string what, string value) =>
        _matches.Contains(value) || ThisRepo(what, value) || (string.Equals(what, PublicPatterns.TicketKey, StringComparison.Ordinal) && _prefixes.Contains(PublicPatterns.Prefix(value)));

    // why: a link into this public repo names nothing private, and main can't hold the link of a pull request not yet made
    private static bool ThisRepo(string what, string value)
    {
        const string repo = "https://github.com/jthorare/agentic-workflow";
        return string.Equals(what, "link", StringComparison.Ordinal) && value.StartsWith(repo, StringComparison.OrdinalIgnoreCase)
            && (value.Length == repo.Length || value[repo.Length] is '/' or '#' or '?');
    }
}
