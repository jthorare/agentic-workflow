using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the last read says about where a card's next reply goes.</summary>
/// <param name="State">Sindri's words, or null before the first read.</param>
internal sealed record CardReplyPlace(CardReplyStateView? State)
{
    /// <summary>Gets a value indicating whether a typed text can go out now. A question of the run is answered with its choices.</summary>
    internal bool TakesText => (IsReady || CanWait) && !Asks;

    /// <summary>Gets where a typed text goes now, or null while it can't go anywhere.</summary>
    internal string? Destination => TakesText ? State?.Target : null;

    /// <summary>Gets a value indicating whether an empty box shows.</summary>
    internal bool HasBox => !Asks && (CanWait || !Is(State?.Availability, "unavailable"));

    // why: no agent runs, but one can be resumed, so a text goes out and waits for it
    private bool CanWait => State?.CanWait == true;

    /// <summary>Gets the question of the card's run, or null.</summary>
    internal string? Question => IsReady && Asks && BoardText.Clean(State?.Question) is { Length: > 0 } asked ? asked : null;

    /// <summary>Gets the reply that is under way or of unknown fate, or null.</summary>
    internal string? Pending => State?.PendingReplyId;

    /// <summary>Gets a value indicating whether a reply is on its way.</summary>
    internal bool IsBusy => Is(State?.Availability, "busy");

    /// <summary>Gets a value indicating whether nobody knows what became of that reply.</summary>
    internal bool CanRelease => Is(State?.Availability, "uncertain") && Pending is not null;

    /// <summary>Gets what the agent said last, or null when this read doesn't tell.</summary>
    // why: Sindri sends no message while a reply is under way, and that is when a person needs it
    internal string? Said => Is(State?.Availability, "busy") || Is(State?.Availability, "uncertain") ? null : CardReplyLine.Clean(State?.LastMessage);

    private bool IsReady => Is(State?.Availability, "ready");

    private bool Asks => Is(State?.Route, "question");

    private static bool Is(string? word, string expected) => string.Equals(word, expected, StringComparison.Ordinal);
}
