using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Runs;

/// <summary>
/// Which board card a run is bound to (boards spec REQ-9), with no I/O: the card its trigger's payload names in 'cardId', as the board templates read it
/// ('{{trigger.payload.cardId}}'), else the card it inherited (<see cref="Inherit"/>): from the run that called it ('cardId' beside 'parentRun'), or from the run whose agent
/// session started it ('launchCard'). A re-run keeps both fields.
/// The run starter and the hands-off cancel both ask here, so a run the gate checked is a run hands-off finds.
/// </summary>
public static class CardBoundRun
{
    /// <summary>The field that names the card, in the payload and beside 'parentRun'.</summary>
    public const string Field = "cardId";

    private const string ParentField = "parentRun";

    // why: a run an agent session started has no 'parentRun' (that field is a workflow call's, and the self-start guard reads it), so its card has a field of its own
    private const string LaunchField = "launchCard";

    /// <summary>The card a trigger names.</summary>
    /// <param name="trigger">The run's trigger as JSON ('{"kind":"manual","payload":{"cardId":"..."}}').</param>
    /// <returns>The payload's card, which wins because the call then names a card on purpose; else the inherited card; null when neither holds the text of a card id.</returns>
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
            return Named(parsed["payload"] as JsonObject) ?? (parsed[ParentField] is JsonValue ? Named(parsed) : null) ?? Named(parsed, LaunchField);
        }
        catch (JsonException)   // boundary: a stored trigger that is not JSON names no card
        {
            return null;
        }
    }

    /// <summary>Binds a new run to the card of the run it comes from: the run that calls it, or the run whose agent session starts it. Writes nothing when that run is bound to no card.</summary>
    /// <param name="trigger">The new run's trigger; a card its payload names still wins.</param>
    /// <param name="from">The run it comes from.</param>
    public static void Inherit(JsonObject trigger, WorkflowRun from)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        ArgumentNullException.ThrowIfNull(from);
        if (CardOf(from.Trigger) is { } card)
        {
            trigger[trigger[ParentField] is JsonValue ? Field : LaunchField] = card.Value;
        }
    }

    private static BoardCardId? Named(JsonObject? holder, string field = Field) =>
        holder?[field] is JsonValue value && value.TryGetValue<string>(out var text) && BoardCardId.TryFrom(text, out var card) ? card : null;
}
