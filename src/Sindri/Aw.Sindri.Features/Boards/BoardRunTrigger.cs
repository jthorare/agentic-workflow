using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a board binding with an outcome column wrote into the trigger of the run it started.</summary>
/// <param name="Card">The card.</param>
/// <param name="Binding">The binding.</param>
/// <param name="BindingRevision">The binding's revision at the start.</param>
/// <param name="CardVersion">The card's version at the start.</param>
internal sealed record BoardRunTrigger(BoardCardId Card, BoardBindingId Binding, long BindingRevision, long CardVersion)
{
    /// <summary>The trigger kind a board binding writes.</summary>
    internal const string Kind = "board_binding";

    /// <summary>The trigger field that holds the card's version at the start. Only a binding with an outcome column writes it.</summary>
    internal const string CardVersionField = "cardVersion";

    /// <summary>Reads a run's trigger, unwrapping a re-run's original trigger so re-running a failed board-bound run still settles the card.</summary>
    /// <param name="trigger">The run's trigger JSON.</param>
    /// <returns>The fields, or null when Auto-move has nothing to do with the run: no binding started it, its binding had no outcome column, or a version before issue 5567 was fixed started it.</returns>
    internal static BoardRunTrigger? Parse(string? trigger) =>
        TryParseOrigin(trigger) is { } origin
        && string.Equals(Text(origin, "kind"), Kind, StringComparison.Ordinal)
        && Text(origin, "cardId") is { } cardText && BoardCardId.TryFrom(cardText, out var card)
        && Text(origin, "bindingId") is { } bindingText && BoardBindingId.TryFrom(bindingText, out var binding)
        && Number(origin, "bindingRevision") is { } revision
        && Number(origin, CardVersionField) is { } version
            ? new BoardRunTrigger(card, binding, revision, version)
            : null;

    /// <summary>Whether this is readable as the trigger of a run that no binding started (by hand, a schedule, a poll). A text that is cut or is not JSON is not known to be one.</summary>
    /// <param name="trigger">The run's trigger.</param>
    /// <returns>True when no binding started the run.</returns>
    internal static bool IsAnother(string? trigger) =>
        TryParseOrigin(trigger) is { } origin && !string.Equals(Text(origin, "kind"), Kind, StringComparison.Ordinal);

    // why: RerunTrigger wraps the source run's trigger under 'original' with top-level kind='rerun'; unwrap once so rerunning a failed stage keeps Auto-move
    private static JsonObject? TryParseOrigin(string? trigger)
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

            return string.Equals(Text(parsed, "kind"), WorkflowRunNumbers.Rerun, StringComparison.Ordinal) && parsed["original"] is JsonObject original
                ? original
                : parsed;
        }
        catch (JsonException)   // boundary: a stored trigger that is not JSON names no binding
        {
            return null;
        }
    }

    private static string? Text(JsonObject holder, string field) => holder[field] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static long? Number(JsonObject holder, string field) => holder[field] is JsonValue value && value.TryGetValue<long>(out var number) ? number : null;
}
