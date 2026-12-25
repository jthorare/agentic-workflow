namespace Aw.Sindri.Core.PublicText;

/// <summary>The line rules of the check for public text: 3 (patterns and secrets), 4 (private names) and 5 (words main does not use).</summary>
public static class PublicTextRules
{
    /// <summary>Checks lines. Rule 4 runs when <paramref name="names"/> is given.</summary>
    /// <param name="lines">What would become public.</param>
    /// <param name="corpus">What main publishes.</param>
    /// <param name="names">The private names, or null.</param>
    /// <param name="isSecret">Whether a line holds a secret.</param>
    /// <returns>One finding per line and rule.</returns>
    public static IReadOnlyList<PublicFinding> Check(IEnumerable<PublicLine> lines, PublicCorpus corpus, PrivateNames? names, Func<string, bool> isSecret)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(isSecret);
        return [.. lines.SelectMany(line => Of(line, corpus, names, isSecret))];
    }

    private static IEnumerable<PublicFinding> Of(PublicLine line, PublicCorpus corpus, PrivateNames? names, Func<string, bool> isSecret)
    {
        PublicFinding Found(int rule, string what) => new(line.Source, line.Line, rule, what);

        var pattern = PublicPatterns.In(line.Text).FirstOrDefault(m => !corpus.Publishes(m.What, m.Value)).What ?? (isSecret(line.Text) ? "secret" : null);
        if (pattern is not null)
        {
            yield return Found(3, pattern);
        }

        if (names?.FoundIn(line.Text) == true)
        {
            yield return Found(4, "private name");
        }

        if (line.Kind != PublicTextKind.Other && PublicWords.Of(line.Text).Any(w => w.Length >= 3 && char.IsLetter(w[0]) && !corpus.Has(w)))
        {
            yield return Found(5, "a word main does not use");
        }
    }
}
