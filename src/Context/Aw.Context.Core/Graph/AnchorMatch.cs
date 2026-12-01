using Aw.Context.Core.Engine;
using Aw.Kernel;

namespace Aw.Context.Core.Graph;

/// <summary>
/// Resolves what a caller names to graph nodes (spec §8.1). The 'node' shape takes a key, an alias or one exact label
/// (case ignored). When that names nothing and the label is not shared by several nodes, one feature still matches when
/// every significant word of the name (two or more, each of length at least 3) sits in its label, in any order and with
/// punctuation ignored. The 'text' shape anchors on nodes whose whole label the question uses: words compared
/// lower-case, a plural 's' dropped, small words and a parenthesized kind ('(command)') ignored. The most specific
/// match wins (a label whose words are all in another match's label gives way to it). Suggestions list nodes that share
/// those words, most first, then a test file (its key or label contains '/__tests__/', '.test.', '.spec.' or 'fixture')
/// after every other node with the same count. Source-hit voting waits for sources that link records to nodes (S-5B).
/// </summary>
public static class AnchorMatch
{
    private const int MaxSuggestions = 5;

    /// <summary>The most keys an error's extension list holds (the host cuts longer arrays).</summary>

    /// <summary>The longest key a typed list carries: the HTTP problem writer cuts longer strings, and a cut key is no key (it stays in the detail).</summary>
    private const int MaxListedKey = 200;

    private static readonly HashSet<string> _small = new(StringComparer.Ordinal)
    {
        "a", "an", "and", "are", "as", "at", "be", "by", "can", "do", "does", "done", "for", "from", "how", "i", "if", "in", "is", "it", "its", "of", "on",
        "or", "s", "the", "this", "that", "to", "was", "what", "when", "where", "which", "who", "why", "with",
    };

    /// <summary>
    /// The node <paramref name="name"/> names: a key, then an alias, then a label (case ignored).
    /// A key is tried first and matched as stored, so the keys a refusal lists stay raw: they are what the next ask sends back (#4674; see <see cref="AnchorScrub"/>).
    /// </summary>
    /// <param name="graph">The graph a caller may see.</param>
    /// <param name="name">A node key, alias or label.</param>
    /// <param name="scrub">The answer's scrubber for a refusal's choice labels and detail (#3045, #4196). Required, so no call site leaves it out without saying so; <see cref="AnchorScrub.None"/> writes the text as stored.</param>
    /// <param name="repos">The repos in scope; a demoted file's code node is never suggested. Null suggests every node.</param>
    /// <param name="pins">The pins the caller sees; a whole-alias match resolves to the pin's concept. Null reads none.</param>
    /// <returns>The node; SND-CONTEXT-037 when a label names several (the message lists them); SND-CONTEXT-003 with suggestions when nothing matches.</returns>
    public static Result<GraphNode> Resolve(GraphSnapshot graph, string name, AnchorScrub scrub, IReadOnlyList<ContextRepo>? repos = null, IAliasPins? pins = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(scrub);
        var trimmed = name.Trim();
        if (NodeKey.TryFrom(trimmed, out var key) && graph.Resolve(key) is { } byKey)
        {
            return byKey;
        }

        var byLabel = graph.Nodes.Where(n => string.Equals(n.Label.Trim(), trimmed, StringComparison.OrdinalIgnoreCase))
            .OrderBy(n => n.Key.Value, StringComparer.Ordinal).ToList();
        if (byLabel.Count == 1)
        {
            return byLabel[0];
        }

        if (byLabel.Count > 1)
        {
            return ContextErrors.AmbiguousAnchor
                .With(scrub.Detail($"'{Shown(trimmed)}' is the name of {byLabel.Count} nodes: {string.Join(", ", byLabel.Select(n => n.Key.Value))} (fix: ask by key)"))
                .WithExtension("candidates", [.. byLabel.Select(n => n.Key.Value).Where(Listable)], SettingsJsonContext.Default.ListString)
                .WithExtension("choices", [.. Choices(byLabel, scrub.Label)], SettingsJsonContext.Default.ListAnchorChoice);
        }

        if (ByAlias(graph, trimmed, pins) is { } aliased)
        {
            return aliased;
        }

        if (NearFeature(graph, trimmed) is { } near)
        {
            return near;
        }

        return Unknown(graph, trimmed, Suggest(graph, Words(trimmed), except: [], repos ?? []), scrub);
    }

    // SND-CONTEXT-003: the detail names the keys to try; the extensions list them bare and as choices with label and kind (#2809).
    // The detail echoes the caller's text, so it leaves through the scrubber like the labels do; the bare keys stay as stored (#4196).
    // The suggested keys stay as stored, like 'candidates' on Resolve: a scrubbed key would pick nothing (#4674).
    private static Error Unknown(GraphSnapshot graph, string trimmed, IReadOnlyList<NodeKey> suggested, AnchorScrub scrub)
    {
        var hint = suggested.Count == 0 ? "sindri context map status" : "try " + string.Join(", ", suggested.Select(k => k.Value));
        var unknown = ContextErrors.UnknownAnchor.With(scrub.Detail($"no node is named '{Shown(trimmed)}' (fix: {hint})"));
        return suggested.Count == 0
            ? unknown
            : unknown.WithExtension("suggestedAnchors", [.. suggested.Select(k => k.Value).Where(Listable)], SettingsJsonContext.Default.ListString)
                .WithExtension("choices", [.. Choices(suggested.Select(graph.Resolve).OfType<GraphNode>(), scrub.Label)], SettingsJsonContext.Default.ListAnchorChoice);
    }

    /// <summary>The nodes a question names by their whole label, and others it comes close to.</summary>
    /// <param name="graph">The graph a caller may see.</param>
    /// <param name="question">The question.</param>
    /// <param name="pins">The pins the caller sees; a question using all the words of one of a pin's aliases anchors on its concept. Null reads none.</param>
    /// <returns>The anchors and suggestions.</returns>
    public static TextAnchors FromText(GraphSnapshot graph, string question, IAliasPins? pins = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(question);
        var words = Words(question);
        var whole = graph.Nodes.Select(n => (Node: n, Words: Words(Unbracketed(n.Label)), Alias: (string?)null))
            .Where(m => m.Words.Count > 0 && m.Words.IsSubsetOf(words)).ToList();
        AddAliasMatches(whole, graph, words, pins);
        var chosen = whole.Where(m => !whole.Exists(o => o.Words.Count > m.Words.Count && m.Words.IsSubsetOf(o.Words)))
            .OrderByDescending(m => m.Words.Count).ThenBy(m => m.Node.Key.Value, StringComparer.Ordinal).ToList();
        var aliases = chosen.Where(m => m.Alias is not null).ToDictionary(m => m.Node.Key.Value, m => m.Alias ?? string.Empty, StringComparer.Ordinal);
        return new TextAnchors([.. chosen.Select(m => m.Node.Key)], Suggest(graph, words, [.. whole.Select(m => m.Node.Key.Value)], [])) { Aliases = aliases };
    }

    private static GraphNode? ByAlias(GraphSnapshot graph, string name, IAliasPins? pins) =>
        pins?.PinByAlias(name) is { } pin ? graph.Resolve(NodeKey.From("concept:" + pin)) : null;

    // A question that uses all the words of one of a pin's aliases anchors on its concept; the node's own label wins a tie, and the longest alias of a pin is the one that counts.
    private static void AddAliasMatches(List<(GraphNode Node, HashSet<string> Words, string? Alias)> whole, GraphSnapshot graph, HashSet<string> words, IAliasPins? pins)
    {
        foreach (var (pin, alias, count) in pins?.AliasesIn(words) ?? [])
        {
            var node = graph.Resolve(NodeKey.From("concept:" + pin));
            var held = node is null ? -1 : whole.FindIndex(m => m.Node.Key == node.Key);
            if (node is null || (held >= 0 && whole[held].Words.Count >= count))
            {
                continue;
            }

            if (held >= 0)
            {
                whole.RemoveAt(held);
            }

            whole.Add((node, Words(alias), alias));
        }
    }

    /// <summary>The line that says an anchor came from a pin's alias.</summary>
    /// <param name="concept">The concept's key.</param>
    /// <param name="alias">The alias, as the owner wrote it; the caller fences it as untrusted text.</param>
    /// <returns>'anchored on concept:billing (alias "payments")'.</returns>
    public static string AliasLine(NodeKey concept, string alias) => $"anchored on {concept.Value} (alias \"{alias}\")";

    /// <summary>The most words of a question matching reads (raised from 256 per owner q93, 2026-10-23).</summary>
    internal const int MaxWords = 4_000;

    /// <summary>The words of a text as matching reads them: lower-case letter and digit runs, small words left out before and after a plural 's' is dropped ('this' is never 'thi').</summary>
    /// <param name="text">The text.</param>
    /// <returns>The words.</returns>
    internal static HashSet<string> Words(string text) =>
        QueryRules.Words(text, MaxWords).Where(w => !_small.Contains(w)).Select(Singular).Where(w => !_small.Contains(w)).ToHashSet(StringComparer.Ordinal);

    /// <summary>One lower-case word as matching reads it: a plural 's' dropped; null for a small word, before or after that.</summary>
    /// <param name="word">The word, lower-cased.</param>
    /// <returns>The significant word, or null.</returns>
    internal static string? Significant(string word)
    {
        if (_small.Contains(word))
        {
            return null;
        }

        var singular = Singular(word);
        return _small.Contains(singular) ? null : singular;
    }

    private static GraphNode? NearFeature(GraphSnapshot graph, string name)
    {
        var words = Words(name).Where(w => w.Length >= 3).ToHashSet(StringComparer.Ordinal);
        if (words.Count < 2)
        {
            return null;
        }

        var hits = graph.Nodes.Where(n => n.Key.Kind == NodeKind.Feature && words.IsSubsetOf(Words(Unbracketed(n.Label)))).Take(2).ToList();
        return hits.Count == 1 ? hits[0] : null;
    }

    private static IReadOnlyList<NodeKey> Suggest(GraphSnapshot graph, HashSet<string> words, IReadOnlyCollection<string> except, IReadOnlyList<ContextRepo> repos) =>
        [.. graph.Nodes.Where(n => !except.Contains(n.Key.Value, StringComparer.Ordinal) && !DemotedCode.IsDemoted(n.Key, repos))
            .Select(n => (n.Key, n.Label, Shared: Words(Unbracketed(n.Label)).Count(w => w.Length >= 3 && words.Contains(w))))
            .Where(m => m.Shared > 0)
            .OrderByDescending(m => m.Shared).ThenBy(m => TestLike(m.Key.Value) || TestLike(m.Label)).ThenBy(m => m.Key.Value, StringComparer.Ordinal)
            .Take(MaxSuggestions).Select(m => m.Key)];

    private static bool TestLike(string text) =>
        text.Contains("/__tests__/", StringComparison.OrdinalIgnoreCase)
        || text.Contains(".test.", StringComparison.OrdinalIgnoreCase)
        || text.Contains(".spec.", StringComparison.OrdinalIgnoreCase)
        || text.Contains("fixture", StringComparison.OrdinalIgnoreCase);

    private static string Singular(string word) =>
        word.Length > 3 && word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal) ? word[..^1] : word;

    /// <summary>A label without its parenthesized parts ('Split vertically (command)' → 'Split vertically').</summary>
    private static string Unbracketed(string label)
    {
        var open = label.IndexOf('(', StringComparison.Ordinal);
        return open <= 0 ? label : label[..open];
    }

    private static string Shown(string text) => text.Length <= 80 && !text.Any(char.IsControl) ? text : "(a long or unusual name)";

    private static bool Listable(string key) => key.Length <= MaxListedKey;

    /// <summary>
    /// The nodes as a person picks them (#2809): the key a pick reads, the label shown (one line, scrubbed, then cut like a key with "…") and the key's scheme as the kind.
    /// A question's suggestions and an SND-CONTEXT-003 or -037 refusal both build their choices here, with the same scrubber (#3045).
    /// </summary>
    /// <param name="nodes">The nodes, in the order of the bare key list beside them.</param>
    /// <param name="label">The answer's scrubber for a label. Required (#4196); null leaves the label as stored and says so at the call site.</param>
    /// <returns>One choice per listable node.</returns>
    public static IReadOnlyList<AnchorChoice> Choices(IEnumerable<GraphNode> nodes, Func<string, string>? label)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        return [.. nodes.Where(n => Listable(n.Key.Value)).Select(n => new AnchorChoice(n.Key.Value, ChoiceLabel(n, label), n.Key.Value[..n.Key.Value.IndexOf(':', StringComparison.Ordinal)]))];
    }

    // Scrubbed before the cut, so a cut never splits a secret the scrubber would have caught; a cut label ends in "…" and stays within the cap (#3045).
    private static string ChoiceLabel(GraphNode node, Func<string, string>? label)
    {
        var line = string.Join(' ', node.Label.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var shown = line.Length == 0 || line.Any(char.IsControl) ? node.Key.Value : line;
        var scrubbed = label is null ? shown : label(shown);
        return scrubbed.Length <= MaxListedKey ? scrubbed : Cut(scrubbed);
    }

    private static string Cut(string text)
    {
        var keep = MaxListedKey - 1;
        return string.Concat(text.AsSpan(0, char.IsHighSurrogate(text[keep - 1]) ? keep - 1 : keep), "…");
    }
}
