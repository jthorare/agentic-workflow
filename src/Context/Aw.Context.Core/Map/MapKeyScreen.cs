using System.Globalization;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Trust;
using Aw.Kernel;

namespace Aw.Context.Core.Map;

/// <summary>
/// The scrub check of a map file's keys (#4840). A key is stored raw and every answer sends it raw, so a key the scrubber
/// would redact or block never enters the map: import and its preview refuse the file (SND-CONTEXT-262), naming the key
/// path and the rule, never the key text.
/// </summary>
// why: internal so only Features can call it; Features sees it through InternalsVisibleTo, and MA0182 only looks inside this assembly
#pragma warning disable MA0182
internal static class MapKeyScreen
{
    private const int Shown = 10;

    /// <summary>The first problems found in <paramref name="map"/>'s keys: nodes, edge ends, aliases, decision records, override targets.</summary>
    /// <param name="map">The checked map, keys as they would be stored.</param>
    /// <param name="egress">The egress scrubber.</param>
    /// <returns>SND-CONTEXT-262 naming each key path (the first ten) and the rule, or null when every key is clean.</returns>
    public static Error? Check(MapImport map, IEgressScrubber egress)
    {
        var hits = new List<string>();
        var graph = map.Graph;
        var impliedRecords = graph.Decisions.Select(d => $"record:{d.Record.Value}").ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < graph.Decisions.Count; i++)
        {
            Screen(egress, graph.Decisions[i].Record.Value, KeyPath($"decisions[{i}].record"), hits);
        }

        for (var i = 0; i < graph.Nodes.Count; i++)
        {
            if (!impliedRecords.Contains(graph.Nodes[i].Key.Value))
            {
                Screen(egress, graph.Nodes[i].Key.Value, KeyPath($"nodes[{i}].key"), hits);
            }
        }

        Edges(graph, egress, hits);
        for (var i = 0; i < graph.Aliases.Count; i++)
        {
            Screen(egress, graph.Aliases[i].Alias.Value, KeyPath($"aliases[{i}].alias"), hits);
            Screen(egress, graph.Aliases[i].Target.Value, KeyPath($"aliases[{i}].target"), hits);
        }

        for (var i = 0; i < map.Overrides.Count; i++)
        {
            Screen(egress, map.Overrides[i].Target.Value, KeyPath($"overrides[{i}].target"), hits);
            Screen(egress, map.Overrides[i].Other?.Value, KeyPath($"overrides[{i}].other"), hits);
        }

        return hits.Count == 0 ? null : Refused(hits);
    }

    /// <summary>Builds the scrubber from the scope's settings and runs <see cref="Check(MapImport, IEgressScrubber)"/>.</summary>
    /// <param name="map">The checked map.</param>
    /// <param name="scope">The caller's scope (its settings hold the extra patterns).</param>
    /// <param name="scrubbers">The scrubber factory.</param>
    /// <returns>The refusal, the settings or pattern error, or null when every key is clean.</returns>
    public static Error? Refusal(MapImport map, ContextScope scope, IScrubberFactory scrubbers)
    {
        var built = SettingsReader.Read(scope.Settings).Bind(s => scrubbers.For(s.ExtraPatterns));
        return built.IsError ? built.Error : Check(map, built.Value.Egress);
    }

    // The implied 'quotes' edges of decisions start at the decision's hash and end at a record key already screened under decisions[].
    private static void Edges(GraphSnapshot graph, IEgressScrubber egress, List<string> hits)
    {
        for (var i = 0; i < graph.Edges.Count; i++)
        {
            if (graph.Edges[i].From.Kind == NodeKind.Decision)
            {
                continue;
            }

            Screen(egress, graph.Edges[i].From.Value, KeyPath($"edges[{i}].from"), hits);
            Screen(egress, graph.Edges[i].To.Value, KeyPath($"edges[{i}].to"), hits);
        }
    }

    private static void Screen(IEgressScrubber egress, string? key, string path, List<string> hits)
    {
        if (key is null)
        {
            return;
        }

        if (Hit(egress, key) is not { } field)
        {
            return;
        }

        if (field.Blocked)
        {
            hits.Add($"{path} matches a scrub rule (blocked)");
        }
        else if (field.Redacted)
        {
            hits.Add($"{path} matches a scrub rule ({RuleId(field.Text)})");
        }
    }

    /// <summary>The one test of "is this key secret-shaped": the egress scrubber redacts or blocks it. Import, its preview and the map build all use it.</summary>
    /// <param name="egress">The egress scrubber.</param>
    /// <param name="key">The key text (the whole value, scheme included).</param>
    /// <returns>The scrub result when the key is secret-shaped, or null when it is clean.</returns>
    public static ScrubbedField? Hit(IEgressScrubber egress, string key)
    {
        var field = egress.Scrub(key);
        return field.Redacted || field.Blocked ? field : null;
    }

    /// <summary>Whether <paramref name="key"/> is secret-shaped.</summary>
    /// <param name="egress">The egress scrubber.</param>
    /// <param name="key">The key text.</param>
    /// <returns>True when the scrubber would redact or block it.</returns>
    public static bool IsSecretShaped(IEgressScrubber egress, string key) => Hit(egress, key) is not null;

    // The rule id is in the first '[REDACTED:<id>]' of the scrubbed text; the key itself is never repeated.
    private static string RuleId(string scrubbed)
    {
        const string Marker = "[REDACTED:";
        var start = scrubbed.IndexOf(Marker, StringComparison.Ordinal);
        var end = start < 0 ? -1 : scrubbed.IndexOf(']', start);
        return end < 0 ? "redacted" : scrubbed[(start + Marker.Length)..end];
    }

    private static string KeyPath(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private static Error Refused(List<string> hits)
    {
        var more = hits.Count > Shown ? string.Create(CultureInfo.InvariantCulture, $"; and {hits.Count - Shown} more") : string.Empty;
        return ContextErrors.MapKeySecret.With($"{string.Join("; ", hits.Take(Shown))}{more}; nothing was written (fix: rename the key, or take the secret out of the path)");
    }
}
