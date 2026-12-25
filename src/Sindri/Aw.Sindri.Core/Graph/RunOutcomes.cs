using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Core.Graph;

/// <summary>Reads a run's outcome from its node runs: the one reader of the run page and of a card's latest run.</summary>
public static class RunOutcomes
{
    private const int MaxText = 200;

    /// <summary>The outcome of the last 'run_outcome' step that succeeded.</summary>
    /// <param name="spec">The revision the run walked, or null when it can't be read.</param>
    /// <param name="rows">The run's node runs.</param>
    /// <returns>The outcome, or null for a run with none.</returns>
    public static RunOutcome? Of(GraphSpec? spec, IReadOnlyList<NodeRun> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (spec is null)
        {
            return null;
        }

        var steps = spec.Nodes.Where(static n => string.Equals(n.Type, "run_outcome", StringComparison.Ordinal)).Select(static n => n.Id).ToHashSet();
        return rows.Where(r => r.Status == NodeRunStatus.Succeeded && steps.Contains(r.NodeId))
            .OrderByDescending(static r => r.EndedAt)
            .ThenByDescending(static r => r.ItemIndex)
            .Select(static r => Read(r.Output))
            .FirstOrDefault(static o => o is not null);
    }

    private static RunOutcome? Read(string? output)
    {
        try
        {
            return output is not null && JsonNode.Parse(output) is JsonObject o && Text(o["kind"]) is { } kind && Text(o["text"]) is { } text && Text(o["by"]) is { } by
                ? new RunOutcome(kind, OneLine(text), by)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string OneLine(string text)
    {
        var line = text.ReplaceLineEndings(" ");
        if (line.Length <= MaxText)
        {
            return line;
        }

        var cut = char.IsHighSurrogate(line[MaxText - 2]) ? MaxText - 2 : MaxText - 1;
        return string.Concat(line.AsSpan(0, cut), "…");
    }

    private static string? Text(JsonNode? node) => node is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;
}
