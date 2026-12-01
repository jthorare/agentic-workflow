using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Schedule;

namespace Aw.Sindri.Features.RunWorkflow;

/// <summary>The trigger of a run somebody starts by hand: a run (POST .../runs) or a test run (POST .../test) hands the workflow the same shape.</summary>
internal static class ManualTrigger
{
    /// <summary>Reads the payload text a caller gave.</summary>
    /// <param name="text">The payload as JSON text, or null for none.</param>
    /// <returns>The payload object, null for none, or SND-GRAPH-106 when the text is not a JSON object.</returns>
    internal static Result<JsonObject?> Payload(string? text)
    {
        if (text is null)
        {
            return (JsonObject?)null;
        }

        try
        {
            return JsonNode.Parse(text) is JsonObject payload ? payload : SindriErrors.GraphBadPayload.With("the payload is valid JSON but not an object; wrap it, for example {\"value\": ...}");
        }
        catch (JsonException e)
        {
            return SindriErrors.GraphBadPayload.With($"the payload is not valid JSON: {e.Message}");
        }
    }

    /// <summary>Builds the trigger a hand start hands the workflow.</summary>
    /// <param name="revision">The revision that runs; a schedule step in it reads its fields from the start time.</param>
    /// <param name="payload">What the manual trigger hands on, or null.</param>
    /// <param name="by">Who started it.</param>
    /// <param name="now">The start time.</param>
    /// <returns>The trigger object.</returns>
    internal static JsonObject Build(WorkflowRevision revision, JsonObject? payload, string by, DateTimeOffset now)
    {
        var trigger = new JsonObject { ["kind"] = WorkflowRunNumbers.Manual, ["payload"] = payload, ["by"] = by };
        if (revision.Spec.Nodes.FirstOrDefault(static n => string.Equals(n.Type, "schedule", StringComparison.Ordinal)) is { } schedule)
        {
            ScheduleStamp.Add(trigger, now, ScheduleStamp.ZoneOf(schedule));   // why: a hand start has no tick; the schedule node's outputs read the start time in the node's zone (#3569)
        }

        return trigger;
    }
}
