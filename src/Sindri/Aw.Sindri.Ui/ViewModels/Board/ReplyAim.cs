namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>
/// Whom the text in one card's reply box was typed for, the same rule for the app and the phone (issue 5942): text never goes to an agent or question the person
/// has not seen. Each app says which destinations take typed text and words its own ask for a second press.
/// </summary>
internal sealed class ReplyAim
{
    /// <summary>What the box says when another agent took over.</summary>
    internal const string AnotherAgent = "Another agent works on this card now. Check your text before you send it.";

    private string? _seen;
    private string? _typedFor;
    private string? _accepted;

    /// <summary>Gets a value indicating whether a send took the new destination and waits to be asked again.</summary>
    internal bool AsksAgain => _accepted is not null;

    /// <summary>Gets a value indicating whether the text in the box was typed while no destination had been seen.</summary>
    internal bool TypedForNobody => _typedFor is { Length: 0 };

    /// <summary>Gets whom the typed text was typed for, or null with an empty box. The phone keeps it over a restart.</summary>
    internal string? TypedFor => _typedFor;

    /// <summary>
    /// Takes what a read shows. A read without a destination keeps the one seen last. When none was seen yet, text typed from then on is for nobody,
    /// so the first destination asks for a second press.
    /// </summary>
    /// <param name="destination">Where typed text goes now, or null.</param>
    /// <param name="typed">Whether the box holds text.</param>
    internal void Shows(string? destination, bool typed)
    {
        _seen = destination ?? _seen ?? string.Empty;
        Types(typed);
        if (!string.Equals(destination, _accepted, StringComparison.Ordinal))
        {
            _accepted = null;
        }
    }

    /// <summary>Takes a change of the box: new text is meant for the destination seen last, an emptied box for nobody.</summary>
    /// <param name="typed">Whether the box holds text.</param>
    internal void Types(bool typed)
    {
        _typedFor = typed ? _typedFor ?? _seen : null;
        _accepted = typed ? _accepted : null;
    }

    /// <summary>Takes a text the app put back into the empty box: it keeps whom it was meant for, not the destination seen last.</summary>
    /// <param name="meant">Where it was first meant to go; empty for nobody.</param>
    internal void GivesBack(string meant) => (_typedFor, _accepted) = (meant, null);

    /// <summary>Tells whether the text was typed for someone else than <paramref name="now"/>.</summary>
    /// <param name="now">Where typed text goes now, or null.</param>
    /// <returns>True when it was.</returns>
    internal bool IsForAnother(string? now) => _typedFor is { } meant && now is not null && !string.Equals(meant, now, StringComparison.Ordinal);

    /// <summary>Takes the new destination; nothing is sent by this.</summary>
    /// <param name="now">Where typed text goes now.</param>
    internal void Accept(string now) => (_typedFor, _accepted) = (now, now);

    /// <summary>A send starts, so no second press is asked for any more.</summary>
    internal void Sends() => _accepted = null;
}
