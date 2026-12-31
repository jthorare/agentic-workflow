using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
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
    /// <param name="board">The board.</param>
    /// <param name="fault">The fault.</param>
    /// <param name="start">Whether an agent starts on it.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>The card, or why there is none that holds the fault.</returns>
    internal async Task<Result<FaultSent>> NewCard(Uri url, FaultBoard board, MarkedFault fault, bool start, CancellationToken cancellationToken)
    {
        var message = NewCardMessage.Of(fault.Sentence, board.Repo);
        // why: as in the add box, the link of an issue makes that issue's card, and the server takes no key beside it
        var ofIssue = NewCardMessage.IsIssueLink(message.Title, board.Repo);
        var added = await api.AddBoardCard(url, new AddBoardCardBody(board.Id, message.Title, LocalKey: ofIssue ? null : _key, TitleMayNameIssue: ofIssue), cancellationToken).ConfigureAwait(true);
        if (added.IsError)
        {
            return added.Error;
        }

        if (added.Value.Card is not { } card)
        {
            return SindriUiErrors.BadAnswer.With("the answer names no card");
        }

        var (path, lost) = await Keep(url, card.Id, fault.Picture, cancellationToken).ConfigureAwait(true);
        if (await AddNotes(url, card, FaultText.Notes(message.Notes, fault.Details, path), cancellationToken).ConfigureAwait(true) is { } unsaved)
        {
            return unsaved;
        }

        // why: an agent the issue's card had before knows nothing of new notes, so it is told; a new card's first message holds them
        var known = ofIssue && (!added.Value.Changed || card.Version > 1);
        var line = known ? Labels.FaultNoted : Labels.FaultCardMade;
        var started = start ? await Start(url, card.Id, known ? FaultText.Message(fault.Sentence, fault.Details, path) : string.Empty, cancellationToken).ConfigureAwait(true) : string.Empty;
        return new FaultSent(card.Id, line + started + lost);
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
        var woke = await Wake(url, card, FaultText.Message(fault.Sentence, fault.Details, path), cancellationToken).ConfigureAwait(true);
        return woke.IsError ? woke.Error : new FaultSent(card, Labels.FaultTold(woke.Value.Outcome) + lost);
    }

    // why: under the notes that are there, so nothing a card got in between, or before, is lost. A lost answer finds its own text at the end
    private async Task<Error?> AddNotes(Uri url, BoardCardRowView card, string notes, CancellationToken cancellationToken)
    {
        if (card.Notes?.EndsWith(notes, StringComparison.Ordinal) == true)
        {
            return null;
        }

        var all = string.IsNullOrEmpty(card.Notes) ? notes : card.Notes + "\n\n" + notes;
        var saved = await api.SetBoardCardDetails(url, new SetBoardCardDetailsBody(card.Id, all, Priority: null, Due: null, Labels: null), cancellationToken).ConfigureAwait(true);
        return saved.IsError ? saved.Error : null;
    }

    // why: the card is made and holds the fault, so an agent that doesn't start is a line and no failure
    private async Task<string> Start(Uri url, string card, string text, CancellationToken cancellationToken)
    {
        var woke = await Wake(url, card, text, cancellationToken).ConfigureAwait(true);
        return " " + (woke.IsError ? Labels.CardStartFailed(woke.Error, resumes: false) : Labels.CardStartOutcome(woke.Value.Outcome));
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
