using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Reads what started a run from its trigger JSON, unwrapping a re-run's original trigger, so re-running a board-bound run is still that board's run.</summary>
public static class BoardRunOrigin
{
    /// <summary>The trigger that first started the run.</summary>
    /// <param name="trigger">The run's trigger JSON.</param>
    /// <returns>The object, or null when the text is empty, not JSON or not an object.</returns>
    public static JsonObject? Of(string? trigger)
    {
        if (string.IsNullOrEmpty(trigger))
        {
            return null;
        }

        try
        {
            if (JsonNode.Parse(trigger) is not JsonObject parsed)
            {
                return null;
            }

            // why: RerunTrigger wraps the source run's trigger under 'original' with a top-level kind 'rerun'
            return IsText(parsed, "kind", out var kind) && string.Equals(kind, WorkflowRunNumbers.Rerun, StringComparison.Ordinal) && parsed["original"] is JsonObject original
                ? original
                : parsed;
        }
        catch (JsonException)   // boundary: a stored trigger that is not JSON names no binding
        {
            return null;
        }
    }

    /// <summary>The card whose column binding started the run.</summary>
    /// <param name="trigger">The run's trigger JSON.</param>
    /// <returns>The card, or null when no binding started the run.</returns>
    public static BoardCardId? Card(string? trigger) =>
        Of(trigger) is { } origin && IsText(origin, "kind", out var kind) && string.Equals(kind, "board_binding", StringComparison.Ordinal)
        && IsText(origin, "cardId", out var text) && BoardCardId.TryFrom(text, out var card)
            ? card
            : null;

    /// <summary>The column a run was started for when a card entered it, or null for any other run.</summary>
    /// <param name="trigger">The run's trigger.</param>
    /// <returns>The column.</returns>
    public static string? EnteredColumn(string? trigger) =>
        Of(trigger) is { } origin && IsText(origin, "kind", out var kind) && string.Equals(kind, "board_binding", StringComparison.Ordinal)
        && IsText(origin, "event", out var happened) && string.Equals(happened, Events.BoardTrigger.EventEnter, StringComparison.Ordinal)
        && IsText(origin, "column", out var column)
            ? column
            : null;

    private static bool IsText(JsonObject holder, string field, out string text)
    {
        text = string.Empty;
        if (holder[field] is JsonValue value && value.TryGetValue<string>(out var found))
        {
            text = found;
            return true;
        }

        return false;
    }
}
