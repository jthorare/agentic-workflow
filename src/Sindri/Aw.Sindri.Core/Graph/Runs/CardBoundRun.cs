using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Runs;

/// <summary>
/// Which board card a run is bound to (boards spec REQ-9), with no I/O: the card its trigger's payload names in 'cardId', as the board templates read it
/// ('{{trigger.payload.cardId}}'), else the card it took over from the run that called it ('cardId' beside 'parentRun', written by 'run_workflow' and kept by a re-run).
/// The run starter and the hands-off cancel both ask here, so a run the gate checked is a run hands-off finds.
/// </summary>
public static class CardBoundRun
{
    /// <summary>The field that names the card, in the payload and beside 'parentRun'.</summary>
    public const string Field = "cardId";

    private const string ParentField = "parentRun";

    /// <summary>The card a trigger names.</summary>
    /// <param name="trigger">The run's trigger as JSON ('{"kind":"manual","payload":{"cardId":"..."}}').</param>
    /// <returns>The payload's card, which wins because the call then names a card on purpose; else the caller's card; null when neither holds the text of a card id.</returns>
    public static BoardCardId? CardOf(string? trigger)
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

            // why: a poll's trigger holds the provider's own fields at the top level, so a 'cardId' there counts only beside the caller's run
            return Named(parsed["payload"] as JsonObject) ?? (parsed[ParentField] is JsonValue ? Named(parsed) : null);
        }
        catch (JsonException)   // boundary: a stored trigger that is not JSON names no card
        {
            return null;
        }
    }

    private static BoardCardId? Named(JsonObject? holder) =>
        holder?[Field] is JsonValue value && value.TryGetValue<string>(out var text) && BoardCardId.TryFrom(text, out var card) ? card : null;
}
