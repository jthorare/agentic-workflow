using System.Text.Json.Nodes;

namespace Aw.Sindri.Core.Graph.Diff;

/// <summary>Finds the steps both revisions have and what differs in each.</summary>
internal static class NodeFieldDiff
{
    /// <summary>The changed steps.</summary>
    /// <param name="older">The older revision's steps.</param>
    /// <param name="newer">The newer revision's steps.</param>
    /// <param name="kinds">The words.</param>
    /// <returns>One change for each step of <paramref name="newer"/> that <paramref name="older"/> has under the same id and that differs, in the newer order.</returns>
    internal static List<DiffNodeChange> Changes(IReadOnlyList<GraphNode> older, IReadOnlyList<GraphNode> newer, DiffKinds kinds)
    {
        var before = new Dictionary<string, GraphNode>(StringComparer.Ordinal);
        foreach (var node in older)
        {
            _ = before.TryAdd(node.Id.Value, node);
        }

        var changes = new List<DiffNodeChange>();
        foreach (var after in newer)
        {
            if (!before.TryGetValue(after.Id.Value, out var was))
            {
                continue;
            }

            var fields = Fields(was, after, kinds);
            if (fields.Count > 0)
            {
                changes.Add(new DiffNodeChange(after.Id, kinds.Of(after.Type), after.Title, fields));
            }
        }

        return changes;
    }

    // kind, title, failure rule, then the settings: the newer revision's keys first, then the keys only the older one had
    private static List<DiffField> Fields(GraphNode was, GraphNode now, DiffKinds kinds)
    {
        var fields = new List<DiffField>();
        if (!string.Equals(was.Type, now.Type, StringComparison.Ordinal))
        {
            fields.Add(new DiffField("type", "Kind", kinds.Of(was.Type), kinds.Of(now.Type)));
        }

        Add(fields, "title", "Title", was.Title, now.Title);
        Add(fields, "onFailure", "When it fails", was.OnFailure, now.OnFailure);
        foreach (var key in now.Config.Select(static p => p.Key).Concat(was.Config.Select(static p => p.Key)).Distinct(StringComparer.Ordinal))
        {
            var (old, current) = (was.Config[key], now.Config[key]);
            if (!JsonNode.DeepEquals(old, current))
            {
                fields.Add(new DiffField(key, kinds.Caption(now.Type, key) ?? kinds.Caption(was.Type, key) ?? key, Text(old), Text(current)));
            }
        }

        return fields;
    }

    private static void Add(List<DiffField> fields, string key, string caption, string? old, string? current)
    {
        if (!string.Equals(old, current, StringComparison.Ordinal))
        {
            fields.Add(new DiffField(key, caption, old, current));
        }
    }

    // a string as itself, anything else as JSON text
    private static string? Text(JsonNode? value) =>
        value is null ? null : value is JsonValue single && single.TryGetValue<string>(out var text) ? text : value.ToJsonString();
}
