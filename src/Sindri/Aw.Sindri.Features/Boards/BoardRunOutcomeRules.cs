using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The pure decision of issue 5567: whether the card of a run that a board binding started moves to the binding's outcome column now that the run ended.
/// The person's changes win: a card that was moved, set hands-off or reopened since the run started stays where it is, and so does a card whose
/// binding was edited, disabled or deleted meanwhile.
/// </summary>
internal static class BoardRunOutcomeRules
{
    /// <summary>The trigger kind a board binding writes.</summary>
    internal const string TriggerKind = "board_binding";

    /// <summary>The trigger field that holds the card's version at the start.</summary>
    internal const string CardVersionField = "cardVersion";

    /// <summary>The card was moved.</summary>
    internal const string Moved = "moved";

    /// <summary>The run failed, was cancelled or timed out.</summary>
    internal const string RunNotSucceeded = "run-not-succeeded";

    /// <summary>The board's Auto-move is off.</summary>
    internal const string AutoMoveOff = "auto-move-off";

    /// <summary>The binding was deleted or disabled.</summary>
    internal const string BindingGone = "binding-gone";

    /// <summary>The binding was edited after it started the run.</summary>
    internal const string BindingChanged = "binding-changed";

    /// <summary>The binding names no outcome column.</summary>
    internal const string NoDestination = "no-destination";

    /// <summary>The card was moved, set hands-off or reopened after the run started.</summary>
    internal const string CardChanged = "card-changed";

    /// <summary>The card is hands-off.</summary>
    internal const string HandsOff = "hands-off";

    /// <summary>The card is gone or archived.</summary>
    internal const string CardGone = "card-gone";

    /// <summary>The run's trigger does not say which version of the card it started for.</summary>
    internal const string NoCardVersion = "no-card-version";

    /// <summary>The idempotency key of the recorded decision for a run.</summary>
    /// <param name="run">The run id.</param>
    /// <returns>The key.</returns>
    internal static string Key(string run) => $"board.binding.settled:{run}";

    /// <summary>Reads what a board binding wrote into a run's trigger.</summary>
    /// <param name="trigger">The run's trigger JSON.</param>
    /// <returns>The fields, or null when no board binding started the run.</returns>
    internal static BoardRunTrigger? Parse(string? trigger)
    {
        if (string.IsNullOrEmpty(trigger))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(trigger) is JsonObject parsed
                && string.Equals(Text(parsed, "kind"), TriggerKind, StringComparison.Ordinal)
                && Text(parsed, "cardId") is { } cardText && BoardCardId.TryFrom(cardText, out var card)
                && Text(parsed, "bindingId") is { } bindingText && BoardBindingId.TryFrom(bindingText, out var binding)
                && Number(parsed, "bindingRevision") is { } revision
                ? new BoardRunTrigger(card, binding, revision, Number(parsed, CardVersionField))
                : null;
        }
        catch (JsonException)   // boundary: a stored trigger that is not JSON names no binding
        {
            return null;
        }
    }

    /// <summary>Decides whether the card moves.</summary>
    /// <param name="trigger">What the binding wrote at the start.</param>
    /// <param name="succeeded">Whether the run succeeded.</param>
    /// <param name="facts">The board, binding and card now.</param>
    /// <returns><see cref="Moved"/> when the card moves to the binding's outcome column, else the reason it stays.</returns>
    internal static string Decide(BoardRunTrigger trigger, bool succeeded, BoardRunFacts facts)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        ArgumentNullException.ThrowIfNull(facts);
        return (succeeded, facts.Board, facts.Binding, facts.Card) switch
        {
            (false, _, _, _) => RunNotSucceeded,
            (_, _, _, null or { Archived: true }) => CardGone,
            (_, null or { AutoMove: false }, _, _) => AutoMoveOff,
            (_, _, null or { Disabled: true }, _) => BindingGone,
            (_, _, { } binding, _) when binding.Revision != trigger.BindingRevision => BindingChanged,
            (_, _, { } binding, _) when string.IsNullOrWhiteSpace(binding.OutcomeDestination) => NoDestination,
            _ when trigger.CardVersion is null => NoCardVersion,
            (_, _, _, { HandsOff: true }) => HandsOff,
            (_, _, { } binding, { } card) when facts.ChangedSince || card.Version < trigger.CardVersion || !string.Equals(card.Column, binding.Column, StringComparison.OrdinalIgnoreCase) => CardChanged,
            _ => Moved,
        };
    }

    private static string? Text(JsonObject holder, string field) => holder[field] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static long? Number(JsonObject holder, string field) => holder[field] is JsonValue value && value.TryGetValue<long>(out var number) ? number : null;
}
