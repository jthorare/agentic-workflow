using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>Brings one fault to a card. It remembers what is done, so a second press after a failure makes no second card, keeps no second picture and tells the agent once.</summary>
/// <param name="api">Sindri's API.</param>
internal sealed class FaultSender(ISindriApi api)
{
    private const int MaxPicture = 20 * 1024 * 1024;

    private readonly string _key = "fault:" + Guid.NewGuid().ToString("N");
    private (string Card, PagePicture Picture, string Path)? _kept;
    private CardWakeBody? _asked;

    /// <summary>Makes a card of the fault, and starts its agent when asked.</summary>
    /// <param name="url">Sindri's address.</param>
    /// <param name="board">The board's id.</param>
    /// <param name="fault">The fault.</param>
    /// <param name="start">Whether an agent starts on it.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>The card, or why there is none that holds the fault.</returns>
    internal async Task<Result<FaultSent>> NewCard(Uri url, string board, MarkedFault fault, bool start, CancellationToken cancellationToken)
    {
        var message = NewCardMessage.Of(fault.Sentence);
        var added = await api.AddBoardCard(url, new AddBoardCardBody(board, message.Title, LocalKey: _key), cancellationToken).ConfigureAwait(true);
        if (added.IsError)
        {
            return added.Error;
        }

        if (added.Value.Card is not { } card)
        {
            return SindriUiErrors.BadAnswer.With("the answer names no card");
        }

        var (path, lost) = await Keep(url, card.Id, fault.Picture, cancellationToken).ConfigureAwait(true);
        var saved = await api.SetBoardCardDetails(url, new SetBoardCardDetailsBody(card.Id, FaultText.Notes(message.Notes, fault.Part, path), Priority: null, Due: null, Labels: null), cancellationToken).ConfigureAwait(true);
        if (saved.IsError)
        {
            return saved.Error;
        }

        var line = start ? await Start(url, card.Id, cancellationToken).ConfigureAwait(true) : Labels.FaultCardMade;
        return new FaultSent(card.Id, line + lost);
    }

    /// <summary>Tells the agent of a card about the fault.</summary>
    /// <param name="url">Sindri's address.</param>
    /// <param name="card">The card's id.</param>
    /// <param name="fault">The fault.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>The card, or why the agent didn't get it.</returns>
    internal async Task<Result<FaultSent>> ToAgent(Uri url, string card, MarkedFault fault, CancellationToken cancellationToken)
    {
        var (path, lost) = await Keep(url, card, fault.Picture, cancellationToken).ConfigureAwait(true);
        var woke = await Wake(url, card, FaultText.Message(fault.Sentence, fault.Part, path), cancellationToken).ConfigureAwait(true);
        return woke.IsError ? woke.Error : new FaultSent(card, Labels.FaultTold(woke.Value.Outcome) + lost);
    }

    // why: the card is made and holds the fault, so an agent that doesn't start is a line and no failure
    private async Task<string> Start(Uri url, string card, CancellationToken cancellationToken)
    {
        var woke = await Wake(url, card, string.Empty, cancellationToken).ConfigureAwait(true);
        return Labels.FaultCardMade + " " + (woke.IsError ? Labels.CardStartFailed(woke.Error, resumes: false) : Labels.CardStartOutcome(woke.Value.Outcome));
    }

    // why: the same words to the same card keep their request id, so Sindri never tells an agent twice when an answer got lost
    private async Task<Result<CardWakeResult>> Wake(Uri url, string card, string text, CancellationToken cancellationToken)
    {
        var body = _asked is { } before && string.Equals(before.Card, card, StringComparison.Ordinal) && string.Equals(before.Text, text, StringComparison.Ordinal)
            ? before
            : new CardWakeBody(Guid.NewGuid().ToString("D"), card, text, "owner");
        _asked = body;
        var woke = await api.WakeCardAgent(url, body, cancellationToken).ConfigureAwait(true);
        if (woke.IsError && KeptRefusal.Of(woke.Error) == false)
        {
            _asked = null;
        }

        return woke;
    }

    // where the picture is kept, and what to say when the fault goes without one
    private async Task<(string? Path, string Lost)> Keep(Uri url, string card, PagePicture? picture, CancellationToken cancellationToken)
    {
        if (picture is null)
        {
            return (null, string.Empty);
        }

        if (_kept is { } kept && string.Equals(kept.Card, card, StringComparison.Ordinal) && ReferenceEquals(kept.Picture, picture))
        {
            return (kept.Path, string.Empty);
        }

        if (picture.Png.Length > MaxPicture)
        {
            return (null, " " + Labels.FaultPictureLost);
        }

        var answer = await api.KeepCardPicture(url, card, picture.Png.ToArray(), cancellationToken).ConfigureAwait(true);
        if (answer.IsError || answer.Value.Path.Length == 0)
        {
            return (null, " " + Labels.FaultPictureLost);
        }

        _kept = (card, picture, answer.Value.Path);
        return (answer.Value.Path, string.Empty);
    }
}
