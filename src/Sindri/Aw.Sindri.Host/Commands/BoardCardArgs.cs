namespace Aw.Sindri.Host.Commands;

/// <summary>The words of a 'sindri board card' verb: the positional words, each '--flag value' once and each switch once.</summary>
/// <param name="Words">The positional words, in order.</param>
/// <param name="Values">The flags that take a value.</param>
/// <param name="Switches">The switches given.</param>
internal sealed record BoardCardArgs(IReadOnlyList<string> Words, IReadOnlyDictionary<string, string> Values, IReadOnlySet<string> Switches)
{
    private static readonly HashSet<string> _valued = new(
        ["--file", "--old", "--title", "--linear-issue", "--key", "--workspace", "--local-key", "--column",
            "--pr", "--run", "--session", "--branch", "--evidence", "--from", "--version", "--reason", "--revert-pr",
            "--text", "--reply-id", "--release", "--notes", "--priority", "--due", "--labels",
            "--request-id", "--repo", "--agent", "--seat", "--cancel", "--board", "--head", "--pack", "--mode", "--baseline-key"],
        StringComparer.Ordinal);

    private static readonly HashSet<string> _switches = new(
        ["--primary", "--json", "--no-start", "--fence", "--no-fence", "--on", "--off", "--stdin", "--owner-attest", "--accept-all"],
        StringComparer.Ordinal);

    /// <summary>Reads <paramref name="args"/>.</summary>
    /// <param name="args">The words after the verb.</param>
    /// <returns>The parsed words; null for an unknown flag, a flag given twice or a valued flag with no value.</returns>
    public static BoardCardArgs? Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var words = new List<string>();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var switches = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Count; i++)
        {
            var word = args[i];
            var ok = !word.StartsWith("--", StringComparison.Ordinal) ? Add(words, word)
                : _switches.Contains(word) ? switches.Add(word)
                : _valued.Contains(word) && i + 1 < args.Count && values.TryAdd(word, args[++i]);
            if (!ok)
            {
                return null;
            }
        }

        return new BoardCardArgs(words, values, switches);
    }

    /// <summary>The value of <paramref name="flag"/>, or null.</summary>
    /// <param name="flag">The flag.</param>
    /// <returns>Its value.</returns>
    public string? Value(string flag) => Values.GetValueOrDefault(flag);

    /// <summary>Whether <paramref name="flag"/> was given.</summary>
    /// <param name="flag">The switch.</param>
    /// <returns>True when it was.</returns>
    public bool Has(string flag) => Switches.Contains(flag);

    /// <summary>Whether only <paramref name="allowed"/> flags were given.</summary>
    /// <param name="allowed">The flags the verb takes.</param>
    /// <returns>True when no other flag was given.</returns>
    public bool Only(params string[] allowed) => Values.Keys.Concat(Switches).All(f => allowed.Contains(f, StringComparer.Ordinal));

    private static bool Add(List<string> words, string word)
    {
        words.Add(word);
        return true;
    }
}
