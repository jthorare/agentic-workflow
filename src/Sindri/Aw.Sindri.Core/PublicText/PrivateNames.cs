using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.PublicText;

/// <summary>
/// Rule 4: the private names of one computer, held in memory only. A name matches as whole words in any case and spelling
/// ('Ada Lind', 'ada-lind', 'AdaLind'); a name of 8 characters or more also inside a longer word. A ticket prefix matches
/// before '-' and a number.
/// </summary>
public sealed class PrivateNames
{
    // why: what a product or this public repo calls things of its own, which a lookup table lists beside the private names
    private static readonly HashSet<string> _everyones = new(StringComparer.Ordinal)
    {
        "linear", "github", "slack", "sindri", "agenticworkflow", "jthorare", "default", "main", "master", "origin", "local",
        "backlog", "todo", "inprogress", "inreview", "done", "canceled", "cancelled", "duplicate", "triage", "bug", "feature", "improvement",
    };

    private readonly Dictionary<string, string[]> _names = new(StringComparer.Ordinal);
    private readonly HashSet<string> _prefixes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The Sindri home the names were read from.</summary>
    public string Home { get; init; } = string.Empty;

    /// <summary>How many names and prefixes are held.</summary>
    public int Count => _names.Count + _prefixes.Count;

    /// <summary>Adds a name; a name of under 3 characters, or one that everyone uses, is left out.</summary>
    /// <param name="name">The name.</param>
    public void Add(string? name)
    {
        var words = PublicWords.Of(name ?? string.Empty);
        var joined = string.Concat(words);
        if (joined.Length >= 3 && !_everyones.Contains(joined))
        {
            _names[joined] = [.. words];
        }
    }

    /// <summary>Adds a person's name: the whole, and each part of it.</summary>
    /// <param name="name">The name.</param>
    public void AddPerson(string? name)
    {
        Add(name);
        foreach (var part in (name ?? string.Empty).Split([' ', '.', '_'], StringSplitOptions.RemoveEmptyEntries))
        {
            Add(part);
        }
    }

    /// <summary>Adds a ticket key's prefix, from a team key or an issue key.</summary>
    /// <param name="key">'ENG' or 'ENG-12'.</param>
    public void AddTicketPrefix(string? key)
    {
        var prefix = key?.Split('-')[0].Trim();
        if (!string.IsNullOrEmpty(prefix))
        {
            _ = _prefixes.Add(prefix);
            Add(prefix);
        }
    }

    internal bool FoundIn(string line)
    {
        foreach (var prefix in _prefixes)
        {
            if (Regex.IsMatch(line, $"(?<![A-Za-z0-9]){Regex.Escape(prefix)}-[0-9]", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(5)))
            {
                return true;
            }
        }

        var words = PublicWords.Of(line);
        for (var start = 0; start < words.Count; start++)
        {
            var run = string.Empty;
            for (var end = start; end < words.Count && run.Length < 80; end++)
            {
                run += words[end];
                if (_names.ContainsKey(run))
                {
                    return true;
                }
            }
        }

        var all = string.Concat(words);
        return _names.Keys.Any(name => name.Length >= 8 && all.Contains(name, StringComparison.Ordinal));
    }
}
