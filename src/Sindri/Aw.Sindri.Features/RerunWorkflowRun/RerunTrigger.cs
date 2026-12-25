using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features.RerunWorkflowRun;

/// <summary>The trigger a re-run hands the workflow: the source run's own, plus where it came from.</summary>
internal static class RerunTrigger
{
    private const string Kind = WorkflowRunNumbers.Rerun;

    /// <summary>Builds the trigger.</summary>
    /// <param name="request">The re-run: its source run, the step it starts from and who asked.</param>
    /// <param name="source">The source run.</param>
    /// <param name="input">What the caller passed, or null.</param>
    /// <param name="continued">What a run that carries on the source run keeps from it, put under the trigger's "continue"; null for a fresh run.</param>
    /// <returns>The trigger object.</returns>
    internal static JsonObject Build(RerunWorkflowRunRequest request, WorkflowRun source, JsonObject? input, JsonObject? continued = null)
    {
        var parsed = Parse(source.Trigger);
        var original = First(parsed);
        var trigger = new JsonObject();
        // why: the source trigger's fields stay at the top, so '{{trigger.payload.repo}}' in a step that runs again reads what it read the first time.
        foreach (var (key, value) in parsed ?? [])
        {
            trigger[key] = value?.DeepClone();
        }

        trigger["kind"] = Kind;
        trigger["of"] = request.Run.Value;
        trigger["fromNode"] = request.FromNode;
        trigger["by"] = request.By;
        trigger["original"] = original?.DeepClone();
        trigger["input"] = input?.DeepClone();
        _ = trigger.Remove("continue");   // why: the source's own continuation is not this run's
        if (continued is not null)
        {
            trigger["continue"] = continued;
        }

        return trigger;
    }

    /// <summary>The run whose node made the branch a continuation of <paramref name="source"/>'s step takes: its own origin when it was itself a continuation of that step.</summary>
    /// <param name="source">The source run.</param>
    /// <param name="node">The step.</param>
    /// <returns>The run id.</returns>
    internal static string OriginOf(WorkflowRun source, string node) =>
        Parse(source.Trigger) is { } parsed && parsed["continue"]?["origin"]?.ToString() is { } origin && string.Equals(parsed["fromNode"]?.ToString(), node, StringComparison.Ordinal)
            ? origin
            : source.Id.Value;

    /// <summary>Whether <paramref name="run"/> continues the step on <paramref name="origin"/>'s branch.</summary>
    /// <param name="run">A run.</param>
    /// <param name="origin">The run whose node made the branch.</param>
    /// <param name="node">The step.</param>
    /// <returns>True when it does.</returns>
    internal static bool Continues(WorkflowRun run, WorkflowRunId origin, string node) =>
        Parse(run.Trigger) is { } parsed && string.Equals(parsed["continue"]?["origin"]?.ToString(), origin.Value, StringComparison.Ordinal) && string.Equals(parsed["fromNode"]?.ToString(), node, StringComparison.Ordinal);

    /// <summary>Whether <paramref name="run"/> is a re-run of <paramref name="source"/> from <paramref name="node"/>.</summary>
    /// <param name="run">A run.</param>
    /// <param name="source">The run it may be a re-run of.</param>
    /// <param name="node">The step.</param>
    /// <returns>True when it is.</returns>
    internal static bool IsRerun(WorkflowRun run, WorkflowRunId source, string node) =>
        Parse(run.Trigger) is { } parsed && string.Equals(parsed["kind"]?.ToString(), Kind, StringComparison.Ordinal)
        && string.Equals(parsed["of"]?.ToString(), source.Value, StringComparison.Ordinal) && string.Equals(parsed["fromNode"]?.ToString(), node, StringComparison.Ordinal);

    // why: a re-run's trigger already holds the first run's trigger as 'original'; carrying the whole re-run trigger would nest one level deeper on every re-run of a re-run
    private static JsonObject? First(JsonObject? source) =>
        source is not null && string.Equals(source["kind"]?.ToString(), Kind, StringComparison.Ordinal) && source["original"] is JsonObject first ? first : source;

    private static JsonObject? Parse(string text)
    {
        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)   // boundary: a stored trigger that is not JSON is carried as no original
        {
            return null;
        }
    }
}
