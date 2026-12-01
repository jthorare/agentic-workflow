using System.Text.Json;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The graph of the revision a run walked, as far as "Re-run from here" needs it: which for_each a step repeats under and what comes before a step. Mirrors the engine's LoopBody.Enclosing and RerunPlan.Before.</summary>
internal sealed class RunSpecRules
{
    private const string ForEach = "for_each";
    private const string Collect = "collect";

    private readonly Dictionary<string, string> _types = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _titles = new(StringComparer.Ordinal);
    private readonly List<(string From, string To)> _edges = [];

    private RunSpecRules()
    {
    }

    /// <summary>Reads a served spec.</summary>
    /// <param name="spec">The workflow's spec object.</param>
    /// <returns>The rules, or null when the spec has no nodes to read.</returns>
    internal static RunSpecRules? From(JsonElement spec)
    {
        if (spec.ValueKind != JsonValueKind.Object || !spec.TryGetProperty("nodes", out var nodes) || nodes.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var rules = new RunSpecRules();
        foreach (var node in nodes.EnumerateArray())
        {
            if (Text(node, "id") is { Length: > 0 } id)
            {
                rules._types[id] = Text(node, "type");
                rules._titles[id] = Text(node, "title");
            }
        }

        if (spec.TryGetProperty("edges", out var edges) && edges.ValueKind == JsonValueKind.Array)
        {
            foreach (var edge in edges.EnumerateArray())
            {
                rules._edges.Add((Text(edge, "from"), Text(edge, "to")));
            }
        }

        return rules;
    }

    /// <summary>Whether the revision has the step.</summary>
    /// <param name="node">The step's id.</param>
    /// <returns>True when the spec names it.</returns>
    internal bool Knows(string node) => _types.ContainsKey(node);

    /// <summary>The step's own title in this revision, else its id.</summary>
    /// <param name="node">The step's id.</param>
    /// <returns>The title.</returns>
    internal string TitleOf(string node) => _titles.GetValueOrDefault(node, string.Empty) is { Length: > 0 } title ? title : node;

    /// <summary>Whether the step is a for_each.</summary>
    /// <param name="node">The step's id.</param>
    /// <returns>True for a for_each step.</returns>
    internal bool IsForEach(string node) => string.Equals(_types.GetValueOrDefault(node), ForEach, StringComparison.Ordinal);

    /// <summary>Whether the step is a collect.</summary>
    /// <param name="node">The step's id.</param>
    /// <returns>True for a collect step.</returns>
    internal bool IsCollect(string node) => string.Equals(_types.GetValueOrDefault(node), Collect, StringComparison.Ordinal);

    /// <summary>The for_each a step runs once per item of: its body steps and its collect. Null for a step that runs once.</summary>
    /// <param name="node">The step's id.</param>
    /// <returns>The for_each step's id, or null.</returns>
    internal string? ForEachOf(string node)
    {
        foreach (var each in _types.Where(static t => string.Equals(t.Value, ForEach, StringComparison.Ordinal)).Select(static t => t.Key))
        {
            if (Repeated(each).Contains(node))
            {
                return each;
            }
        }

        return null;
    }

    /// <summary>Every step the step reads from, directly or not (not the step itself).</summary>
    /// <param name="node">The step's id.</param>
    /// <returns>The step ids.</returns>
    internal HashSet<string> Before(string node)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { node };
        var queue = new Queue<string>([node]);
        while (queue.TryDequeue(out var current))
        {
            foreach (var parent in _edges.Where(e => string.Equals(e.To, current, StringComparison.Ordinal)).Select(static e => e.From).Where(seen.Add))
            {
                queue.Enqueue(parent);
            }
        }

        _ = seen.Remove(node);
        return seen;
    }

    // why: walks out from the for_each along the edges and stops at a collect, as LoopBody.Reach does; what it reached, collect included, repeats per item
    private HashSet<string> Repeated(string forEach)
    {
        var reached = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>([forEach]);
        while (queue.TryDequeue(out var from))
        {
            foreach (var target in _edges.Where(e => string.Equals(e.From, from, StringComparison.Ordinal)).Select(static e => e.To))
            {
                var type = _types.GetValueOrDefault(target, string.Empty);
                if (string.Equals(type, ForEach, StringComparison.Ordinal) || !reached.Add(target))
                {
                    continue;
                }

                if (!string.Equals(type, Collect, StringComparison.Ordinal))
                {
                    queue.Enqueue(target);
                }
            }
        }

        return reached;
    }

    private static string Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
}
