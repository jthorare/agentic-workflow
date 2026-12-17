using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Runs;

/// <summary>
/// Which board card a run is bound to (boards spec REQ-9), with no I/O: the card its trigger's payload names in 'cardId', as the board templates read it
/// ('{{trigger.payload.cardId}}'). The run starter and the hands-off cancel both ask here, so a run the gate checked is a run hands-off finds.
/// </summary>
public static class CardBoundRun
{
    /// <summary>The payload field that names the card.</summary>
    public const string Field = "cardId";

    /// <summary>The card a trigger names.</summary>
    /// <param name="trigger">The run's trigger as JSON ('{"kind":"manual","payload":{"cardId":"..."}}').</param>
    /// <returns>The card; null when the trigger has no payload object, no 'cardId' text in it, or text that is not a card id.</returns>
    public static BoardCardId? CardOf(string? trigger)
    {
        if (string.IsNullOrEmpty(trigger))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(trigger) is JsonObject parsed && parsed["payload"] is JsonObject payload && payload[Field] is JsonValue value
                && value.TryGetValue<string>(out var text) && BoardCardId.TryFrom(text, out var card)
                ? card
                : null;
        }
        catch (JsonException)   // boundary: a stored trigger that is not JSON names no card
        {
            return null;
        }
    }
}
