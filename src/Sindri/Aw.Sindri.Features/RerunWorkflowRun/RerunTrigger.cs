using System.Text.Json;
using System.Text.Json.Nodes;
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
    /// <returns>The trigger object.</returns>
    internal static JsonObject Build(RerunWorkflowRunRequest request, WorkflowRun source, JsonObject? input)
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
        return trigger;
    }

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
