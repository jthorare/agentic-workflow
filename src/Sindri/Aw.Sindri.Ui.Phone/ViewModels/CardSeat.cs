using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// What the last read says about the card's seat. Without a seat the page is as it was before Sindri had one. The phone sends nothing to a seat whose route,
/// state or occupant it doesn't know.
/// </summary>
/// <param name="Seat">Sindri's words, or null: an older Sindri, one that hasn't built the seat, or one whose wake call answered "not built" while the reply call takes the text.</param>
internal sealed record CardSeat(CardAgentSeatView? Seat)
{
    private static readonly string[] _routes = ["reply", "wake", "none"];
    private static readonly string[] _states = ["none", "starting", "working", "asking", "idle", "reconnecting", "continuing", "paused", "ended"];
    private static readonly string[] _occupants = ["step", "mate", "none"];

    /// <summary>Gets a value indicating whether Sindri wakes the card's agent with a typed text.</summary>
    internal bool Wakes => IsKnown && Is(There?.Route, "wake");

    /// <summary>Gets a value indicating whether nothing may be sent: the seat takes no text, or this app doesn't know what it says.</summary>
    internal bool Blocks => There is { } seat && !(IsKnown && !Is(seat.Route, "none"));

    /// <summary>Gets a value indicating whether the seat says something this app doesn't know.</summary>
    internal bool IsUnknown => There is not null && !IsKnown;

    /// <summary>Gets the seat's number, which a wake names so that nothing goes to another agent.</summary>
    internal long Generation => There?.Generation ?? 0;

    /// <summary>Gets the messages that wait for the agent, oldest first.</summary>
    internal IReadOnlyList<CardSeatWaitingView> Waiting => There?.Waiting ?? [];

    // why: a seat that names the wake call as not built promises nothing, so the page stays as before
    private CardAgentSeatView? There => Is(Seat?.Route, "none") && Is(Seat?.Refusal?.Code, CardMateWords.NotBuilt) ? null : Seat;

    private bool IsKnown => There is { } seat && _routes.Contains(seat.Route, StringComparer.Ordinal) && _states.Contains(seat.State, StringComparer.Ordinal) && _occupants.Contains(seat.Occupant, StringComparer.Ordinal);

    private static bool Is(string? word, string expected) => string.Equals(word, expected, StringComparison.Ordinal);

    /// <summary>The sentence under the box.</summary>
    /// <returns>It, or null where the words of a reply hold: no seat, or a text that goes to a live agent as before.</returns>
    internal string? Status() => There switch
    {
        null => null,
        _ when !IsKnown => CardMateWords.UnknownState,
        { Route: "none" } closed => CardMateWords.Closed(closed.Refusal),
        { Recovery: { } recovery } when CardMateWords.Recovery(recovery, Wakes) is { } words => words,
        { Route: "wake" } wakes => CardMateWords.Wakes(wakes),
        _ => null,
    };
}
