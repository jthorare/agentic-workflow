using System.Globalization;
using System.Text.Json;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Overrides;
using Aw.Context.Core.Trust;
using Aw.Kernel;

namespace Aw.Context.Core.Map;

/// <summary>
/// The scrub check of a map file's text (#4840). Keys, labels, attributes and evidence are stored raw and answers send them raw,
/// so a value the scrubber would redact or block never enters the map: import and its preview refuse the file (SND-CONTEXT-262),
/// naming the field and the rule, never the text.
/// </summary>
// why: internal so only Features can call it; Features sees it through InternalsVisibleTo, and MA0182 only looks inside this assembly
#pragma warning disable MA0182
internal static class MapKeyScreen
{
    private const int Shown = 10;

    /// <summary>The first problems in the file's text. It reads the document before the validator, whose messages quote keys, and so counts entries as the file does.</summary>
    /// <param name="document">The parsed file.</param>
    /// <param name="egress">The egress scrubber.</param>
    /// <returns>SND-CONTEXT-262 naming each field (the first ten) and the rule, or null when every field is clean.</returns>
    public static Error? Check(MapDocument document, IEgressScrubber egress)
    {
        var hits = new Hits(egress);
        Graph(document, hits);
        Others(document, hits);
        return hits.Found.Count == 0 ? null : Refused(hits.Found);
    }

    /// <summary>Builds the scrubber from the scope's settings and runs <see cref="Check(MapDocument, IEgressScrubber)"/>.</summary>
    /// <param name="document">The parsed file.</param>
    /// <param name="scope">The caller's scope (its settings hold the extra patterns).</param>
    /// <param name="scrubbers">The scrubber factory.</param>
    /// <returns>The refusal, the settings or pattern error, or null when every field is clean.</returns>
    public static Error? Refusal(MapDocument document, ContextScope scope, IScrubberFactory scrubbers)
    {
        var built = SettingsReader.Read(scope.Settings).Bind(s => scrubbers.For(s.ExtraPatterns));
        return built.IsError ? built.Error : Check(document, built.Value.Egress);
    }

    /// <summary>Every field of a node, outside its evidence, that holds a key, a path or free text.</summary>
    /// <param name="node">The node.</param>
    /// <returns>Each field's name in the file and its text.</returns>
    public static IEnumerable<(string Field, string? Text)> Fields(GraphNode node) =>
        [("key", node.Key.Value), ("label", node.Label), .. Strings(node.Attributes).Select(static text => ("attributes", (string?)text))];

    /// <summary>Every field of an edge, outside its evidence, that holds a key.</summary>
    /// <param name="edge">The edge.</param>
    /// <returns>Each field's name in the file and its text.</returns>
    public static IEnumerable<(string Field, string? Text)> Fields(GraphEdge edge) => [("from", edge.From.Value), ("to", edge.To.Value)];

    /// <summary>Every field of one piece of evidence.</summary>
    /// <param name="evidence">The record and span.</param>
    /// <returns>Each field's name in the file and its text.</returns>
    public static IEnumerable<(string Field, string? Text)> Fields(EvidenceRef evidence) => [("record", evidence.Key.Value), ("span", evidence.Span)];

    /// <summary>Every field of an override row, outside its proposal, that holds a key or free text.</summary>
    /// <param name="row">The row.</param>
    /// <returns>Each field's name in the file and its text.</returns>
    public static IEnumerable<(string Field, string? Text)> Fields(MapOverride row) =>
        [("target", row.Target.Value), ("other", row.Other?.Value), ("label", row.Label), ("rejection", row.Rejection), ("who", row.Who)];

    /// <summary>Every field of a proposal, outside its evidence, that holds a key or free text.</summary>
    /// <param name="proposal">The proposal.</param>
    /// <returns>Each field's name in the file and its text.</returns>
    public static IEnumerable<(string Field, string? Text)> Fields(ProposalPayload proposal) =>
        [("run", proposal.Run), ("parent", proposal.Parent?.Value), ("quote", proposal.Quote)];

    /// <summary>The one test of "is this text secret-shaped": the egress scrubber redacts or blocks it. Import, its preview and the map build all use it.</summary>
    /// <param name="egress">The egress scrubber.</param>
    /// <param name="text">The whole value.</param>
    /// <returns>The scrub result when the text is secret-shaped, or null when it is clean.</returns>
    public static ScrubbedField? Hit(IEgressScrubber egress, string text)
    {
        var field = egress.Scrub(text);
        return field.Redacted || field.Blocked ? field : null;
    }

    // why: the validator reports a null entry, so this screen only has to step over one
    private static void Graph(MapDocument document, Hits hits)
    {
        for (var i = 0; i < (document.Nodes?.Count ?? 0); i++)
        {
            if (document.Nodes![i] is { } node)
            {
                var at = Name($"nodes[{i}]");
                hits.Screen(at, Fields(node));
                hits.Screen(at, node.Evidence);
            }
        }

        for (var i = 0; i < (document.Edges?.Count ?? 0); i++)
        {
            if (document.Edges![i] is { } edge)
            {
                var at = Name($"edges[{i}]");
                hits.Screen(at, Fields(edge));
                hits.Screen(at, edge.Evidence);
            }
        }
    }

    private static void Others(MapDocument document, Hits hits)
    {
        for (var i = 0; i < (document.Aliases?.Count ?? 0); i++)
        {
            var a = document.Aliases![i];
            hits.Screen(Name($"aliases[{i}]"), [("alias", a?.Alias.Value), ("target", a?.Target.Value)]);
        }

        for (var i = 0; i < (document.Decisions?.Count ?? 0); i++)
        {
            var d = document.Decisions![i];
            hits.Screen(Name($"decisions[{i}]"), [("record", d?.Record.Value), ("quote", d?.Quote), ("wording", d?.Wording)]);
        }

        for (var i = 0; i < (document.Overrides?.Count ?? 0); i++)
        {
            Override(document.Overrides![i], Name($"overrides[{i}]"), hits);
        }

        for (var i = 0; i < (document.Orphaned?.Count ?? 0); i++)
        {
            hits.Screen("orphaned", [(Name($"[{i}]"), document.Orphaned![i]?.Value)], separator: string.Empty);
        }
    }

    private static void Override(MapOverride? row, string at, Hits hits)
    {
        if (row is null)
        {
            return;
        }

        hits.Screen(at, Fields(row));
        if (row.Proposal is { } proposal)
        {
            hits.Screen($"{at}.proposal", Fields(proposal));
            hits.Screen($"{at}.proposal", proposal.Evidence);
        }
    }

    // why: a property name is as much stored text as a value is; neither is named in a message
    private static IEnumerable<string> Strings(JsonElement? element) => element is not { } value
        ? []
        : value.ValueKind switch
        {
            JsonValueKind.String => [value.GetString()!],
            JsonValueKind.Array => value.EnumerateArray().SelectMany(static item => Strings(item)),
            JsonValueKind.Object => value.EnumerateObject().SelectMany(static p => Strings(p.Value).Prepend(p.Name)),
            _ => [],
        };

    // The rule id is in the first '[REDACTED:<id>]' of the scrubbed text; the key itself is never repeated.
    private static string RuleId(string scrubbed)
    {
        const string Marker = "[REDACTED:";
        var start = scrubbed.IndexOf(Marker, StringComparison.Ordinal);
        var end = start < 0 ? -1 : scrubbed.IndexOf(']', start);
        return end < 0 ? "redacted" : scrubbed[(start + Marker.Length)..end];
    }

    private static string Name(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private static Error Refused(List<string> hits)
    {
        var more = hits.Count > Shown ? string.Create(CultureInfo.InvariantCulture, $"; and {hits.Count - Shown} more") : string.Empty;
        return ContextErrors.MapKeySecret.With($"{string.Join("; ", hits.Take(Shown))}{more}; nothing was written (fix: rename it, or take the secret out of the field)");
    }

    private sealed class Hits(IEgressScrubber egress)
    {
        public List<string> Found { get; } = [];

        public void Screen(string at, IReadOnlyList<EvidenceRef>? evidence)
        {
            for (var i = 0; i < (evidence?.Count ?? 0); i++)
            {
                if (evidence![i] is { } item)
                {
                    Screen(Name($"{at}.evidence[{i}]"), Fields(item));
                }
            }
        }

        public void Screen(string at, IEnumerable<(string Field, string? Text)> fields, string separator = ".")
        {
            foreach (var (field, text) in fields)
            {
                if (text is not null && Hit(egress, text) is { } hit)
                {
                    Found.Add($"{at}{separator}{field} matches a scrub rule ({(hit.Blocked ? "blocked" : RuleId(hit.Text))})");
                }
            }
        }
    }
}
