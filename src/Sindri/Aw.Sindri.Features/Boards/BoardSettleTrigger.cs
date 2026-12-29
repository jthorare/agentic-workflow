using System.Text.Json.Nodes;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Whether a run's stored trigger ties it to one card, for 'board_settle'. It stands in for the workflow-to-board binding, which Sindri does not record yet (issue 5248). Only fields Sindri itself writes
/// decide who started the run ('kind', 'event', 'by'): a request's body lands under 'payload', and a poll writes its own fields over the provider's.
/// </summary>
internal static class BoardSettleTrigger
{
    private const string OwnerPrefix = "human:";
    private const string Event = "connection_event";

    /// <summary>Whether the trigger ties its run to <paramref name="card"/>: GitHub reported that the card's own PR merged, or the owner started the run by hand for this card. A re-run counts when the owner asked for it and its first trigger does.</summary>
    /// <param name="trigger">The stored trigger.</param>
    /// <param name="card">The card as the views hold it.</param>
    /// <returns>True when it does; false for every other trigger (a session, a workflow call, a schedule, text that is not a trigger).</returns>
    internal static bool Ties(string trigger, BoardCardRow card)
    {
        if (JsonObjects.TryParse(trigger) is not { } parsed)
        {
            return false;
        }

        if (!string.Equals(JsonObjects.Text(parsed, "kind"), WorkflowRunNumbers.Rerun, StringComparison.Ordinal))
        {
            return First(parsed, card);
        }

        return ByOwner(parsed) && parsed["original"] is JsonObject original && First(original, card);
    }

    /// <summary>Whether the trigger is GitHub's word that the card's own PR merged: the merge event itself, or the owner's re-run of one.</summary>
    /// <param name="trigger">The stored trigger of a run <see cref="Ties"/> accepted.</param>
    /// <param name="card">The card as the views hold it.</param>
    /// <param name="headSha">The merged PR's head commit sha the event carried, or null.</param>
    /// <returns>True when it is; false for a start by hand.</returns>
    internal static bool SaysMerged(string trigger, BoardCardRow card, out string? headSha)
    {
        headSha = null;
        var parsed = JsonObjects.TryParse(trigger);
        var first = parsed is not null && string.Equals(JsonObjects.Text(parsed, "kind"), WorkflowRunNumbers.Rerun, StringComparison.Ordinal)
            ? parsed["original"] as JsonObject
            : parsed;
        if (first is null || !string.Equals(JsonObjects.Text(first, "kind"), Event, StringComparison.Ordinal) || !Ties(trigger, card))
        {
            return false;
        }

        headSha = JsonObjects.Text(first, "headSha");
        return true;
    }

    private static bool First(JsonObject trigger, BoardCardRow card) => JsonObjects.Text(trigger, "kind") switch
    {
        Event => string.Equals(JsonObjects.Text(trigger, "event"), EventKind.GitHubPrMerged.Key, StringComparison.Ordinal) && SamePull(trigger, card.PrimaryPr),
        WorkflowRunNumbers.Manual => ByOwner(trigger) && CardBoundRun.CardOf(trigger.ToJsonString()) is { } bound && bound == card.Id,
        _ => false,
    };

    /// <summary>Whether a trigger's own fields name the PR, as the trigger of a GitHub event does.</summary>
    /// <param name="trigger">The parsed trigger.</param>
    /// <param name="primaryPr">The PR, 'owner/name#42', or null.</param>
    /// <returns>True when both name the same PR.</returns>
    internal static bool SamePull(JsonObject trigger, string? primaryPr) =>
        BoardPr.TryParse(primaryPr, out var repo, out var number)
        && string.Equals(JsonObjects.Text(trigger, "repo"), repo, StringComparison.OrdinalIgnoreCase)
        && trigger["number"] is JsonValue value && value.TryGetValue<long>(out var merged) && merged == number;

    private static bool ByOwner(JsonObject trigger) => JsonObjects.Text(trigger, "by")?.StartsWith(OwnerPrefix, StringComparison.Ordinal) == true;

    /// <summary>Whether a person started the run.</summary>
    internal static bool StartedByOwner(string trigger) =>
        JsonObjects.TryParse(trigger) is { } parsed && ByOwner(parsed);
}
