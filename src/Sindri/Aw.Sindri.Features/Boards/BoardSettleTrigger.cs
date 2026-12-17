using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Whether a run's stored trigger ties it to one card, for 'board_settle'. It stands in for the workflow-to-board binding, which Sindri does not record yet (issue 5248). Only fields Sindri itself writes
/// decide who started the run ('kind', 'event', 'by'): a request's body lands under 'payload', and a poll writes its own fields over the provider's.
/// </summary>
internal static class BoardSettleTrigger
{
    private const string OwnerPrefix = "human:";
    private const string Manual = "manual";
    private const string Event = "connection_event";

    /// <summary>Whether the trigger ties its run to <paramref name="card"/>: GitHub reported that the card's own PR merged, or the owner started the run by hand for this card. A re-run counts when the owner asked for it and its first trigger does.</summary>
    /// <param name="trigger">The stored trigger.</param>
    /// <param name="card">The card as the views hold it.</param>
    /// <returns>True when it does; false for every other trigger (a session, a workflow call, a schedule, text that is not a trigger).</returns>
    internal static bool Ties(string trigger, BoardCardRow card)
    {
        if (Parse(trigger) is not { } parsed)
        {
            return false;
        }

        if (!string.Equals(Text(parsed, "kind"), WorkflowRunNumbers.Rerun, StringComparison.Ordinal))
        {
            return First(parsed, card);
        }

        return ByOwner(parsed) && parsed["original"] is JsonObject original && First(original, card);
    }

    private static bool First(JsonObject trigger, BoardCardRow card) => Text(trigger, "kind") switch
    {
        Event => string.Equals(Text(trigger, "event"), EventKind.GitHubPrMerged.Key, StringComparison.Ordinal) && SamePull(trigger, card.PrimaryPr),
        Manual => ByOwner(trigger) && CardBoundRun.CardOf(trigger.ToJsonString()) is { } bound && bound == card.Id,
        _ => false,
    };

    private static bool SamePull(JsonObject trigger, string? primaryPr) =>
        BoardPr.TryParse(primaryPr, out var repo, out var number)
        && string.Equals(Text(trigger, "repo"), repo, StringComparison.OrdinalIgnoreCase)
        && trigger["number"] is JsonValue value && value.TryGetValue<long>(out var merged) && merged == number;

    private static bool ByOwner(JsonObject trigger) => Text(trigger, "by")?.StartsWith(OwnerPrefix, StringComparison.Ordinal) == true;

    private static string? Text(JsonObject holder, string field) => holder[field] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static JsonObject? Parse(string text)
    {
        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)   // boundary: a stored trigger that is not JSON ties its run to no card
        {
            return null;
        }
    }
}
