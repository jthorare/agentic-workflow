using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Graph.Runs;

/// <summary>
/// Which board card a run is bound to (boards spec REQ-9), with no I/O: the card its trigger's payload names in 'cardId', as the board templates read it
/// ('{{trigger.payload.cardId}}'), else the card it inherited (<see cref="Inherit"/>): from the run that called it ('cardId' beside 'parentRun'), or from the run whose agent
/// session started it, or from the card whose own agent started it ('launchCard'). A re-run keeps both fields.
/// The run starter and the hands-off cancel both ask here, so a run the gate checked is a run hands-off finds.
/// </summary>
public static class CardBoundRun
{
    /// <summary>The field that names the card, in the payload and beside 'parentRun'.</summary>
    public const string Field = "cardId";

    /// <summary>The field only Sindri writes: the board stamps it on a run it starts, and <see cref="Inherit"/> hands it on to a run that counts for the same card. A step's files follow it.</summary>
    public const string StampedField = "boardCard";

    private const string ParentField = "parentRun";

    // why: a run an agent session started has no 'parentRun' (that field is a workflow call's, and the self-start guard reads it), so its card has a field of its own
    private const string LaunchField = "launchCard";

    /// <summary>The field that names the run whose agent session started a run.</summary>
    public const string LaunchRunField = "launchRun";

    /// <summary>The field that names the launch whose agent session asked for a run on its own card. Only Sindri writes it.</summary>
    public const string AskedByField = "sindriAskedBy";

    /// <summary>The launch that asked for a run.</summary>
    /// <param name="trigger">The run's trigger as JSON.</param>
    /// <returns>The launch, or null when no agent session asked or the trigger is not a JSON object.</returns>
    public static LaunchId? AskedBy(string? trigger)
    {
        try
        {
            return !string.IsNullOrEmpty(trigger) && JsonNode.Parse(trigger) is JsonObject parsed && parsed[AskedByField] is JsonValue value
                && value.TryGetValue<string>(out var text) && LaunchId.TryFrom(text, out var launch) ? launch : null;
        }
        catch (JsonException)   // boundary: a stored trigger that is not JSON names no launch
        {
            return null;
        }
    }

    /// <summary>The run that started a run: the one whose agent session started or ran it again, else the one that called it.</summary>
    /// <param name="trigger">The run's trigger as JSON.</param>
    /// <returns>The run's id, or null when no run started it or the trigger is not a JSON object.</returns>
    public static string? StartedBy(string? trigger)
    {
        if (string.IsNullOrEmpty(trigger))
        {
            return null;
        }

        try
        {
            var parsed = JsonNode.Parse(trigger) as JsonObject;
            return (parsed?[LaunchRunField] ?? parsed?[ParentField]) is JsonValue value && value.TryGetValue<string>(out var run) ? run : null;
        }
        catch (JsonException)   // boundary: a stored trigger that is not JSON names no run
        {
            return null;
        }
    }

    /// <summary>The card a trigger names.</summary>
    /// <param name="trigger">The run's trigger as JSON ('{"kind":"manual","payload":{"cardId":"..."}}').</param>
    /// <returns>The launching session's card when set (a session bound to a card cannot override it with a payload); else the payload's card; else the calling run's card; null when none holds the text of a card id.</returns>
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

            // why: a session's launchCard cannot be bypassed by a payload naming another card; a poll's trigger holds the provider's own fields at the top level, so a 'cardId' there counts only beside the caller's run
            return Named(parsed, LaunchField) ?? Named(parsed["payload"] as JsonObject) ?? (parsed[ParentField] is JsonValue ? Named(parsed) : null);
        }
        catch (JsonException)   // boundary: a stored trigger that is not JSON names no card
        {
            return null;
        }
    }

    /// <summary>The card Sindri itself put on a run; never one a caller's payload names.</summary>
    /// <param name="trigger">The run's trigger as JSON.</param>
    /// <returns>The card, or null.</returns>
    public static BoardCardId? StampedCardOf(string? trigger)
    {
        try
        {
            return string.IsNullOrEmpty(trigger) || JsonNode.Parse(trigger) is not JsonObject parsed ? null : Named(parsed, StampedField);
        }
        catch (JsonException)   // boundary: a stored trigger that is not JSON names no card
        {
            return null;
        }
    }

    /// <summary>Binds a new run to the card of the run it comes from: the run that calls it, or the run whose agent session starts it. Writes nothing when that run is bound to no card.</summary>
    /// <param name="trigger">The new run's trigger; a workflow call's payload card wins over its caller's, while a session's launchCard cannot be bypassed by a payload card.</param>
    /// <param name="from">The run it comes from.</param>
    public static void Inherit(JsonObject trigger, WorkflowRun from)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        ArgumentNullException.ThrowIfNull(from);
        if (CardOf(from.Trigger) is { } card)
        {
            trigger[trigger[ParentField] is JsonValue ? Field : LaunchField] = card.Value;
        }

        // why: a step sees the files of its own card, so the stamp goes on only when the new run counts for that card
        if (StampedCardOf(from.Trigger) is { } stamped)
        {
            if (CardOf(trigger.ToJsonString()) == stamped)
            {
                trigger[StampedField] = stamped.Value;
            }
            else
            {
                _ = trigger.Remove(StampedField);
            }
        }
    }

    /// <summary>Binds a new run to <paramref name="card"/>, the card of the agent session that starts it.</summary>
    /// <param name="trigger">The new run's trigger; the card wins over a card its payload names.</param>
    /// <param name="card">The card.</param>
    public static void Bind(JsonObject trigger, BoardCardId card)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        trigger[LaunchField] = card.Value;
    }

    /// <summary>Lets a bound run see <paramref name="card"/>'s files: only for a card Sindri itself knows, never one a payload names.</summary>
    /// <param name="trigger">The new run's trigger.</param>
    /// <param name="card">The card the run is bound to.</param>
    public static void Stamp(JsonObject trigger, BoardCardId card)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        trigger[StampedField] = card.Value;
    }

    private static BoardCardId? Named(JsonObject? holder, string field = Field) =>
        holder?[field] is JsonValue value && value.TryGetValue<string>(out var text) && BoardCardId.TryFrom(text, out var card) ? card : null;
}
