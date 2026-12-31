using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The Start of a card (<see cref="BoardHubViewModel"/>, continued): the wake call starts the card's agent, or resumes the conversation of the one that ended. It makes no work item and moves no card (issue 6086).</summary>
internal sealed partial class BoardHubViewModel
{
    // the outcomes that say Sindri has the text
    private static readonly string[] _takenOutcomes = ["started", "resumed", "answered", "delivered", "queued"];

    private const string NeedsRepoCode = "SND-WAKE-017";
    private const string SeatChangedCode = "SND-WAKE-004";

    // the refusals after which Sindri holds nothing under the id, whether or not they say so: a used id and a start that is not built
    private static readonly string[] _nothingKept = ["SND-WAKE-005", "SND-WAKE-099", "SND-BOARD-013"];

    // a start that Sindri may hold, by card: the next press sends the same request, so Sindri starts no second agent
    private readonly Dictionary<string, (CardWakeBody Body, long Generation, string? Session)> _unsureStarts = new(StringComparer.Ordinal);

    // what the card's panel and seat showed when the button was pressed
    private sealed record RailPress(bool Tab, long Generation, string? Session, SeatMark? Seen);

    private async Task<Error?> StartCardAsync(BoardCardViewModel card, CardStartAsk ask, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return null;
        }

        // why: a Start pressed on the column card opens the card, so its terminal is where the agent appears
        if (!ReferenceEquals(SelectedCard, card))
        {
            SelectCard(card);
        }

        ShowTerminalForPress();
        var body = StartRequest(card.Id, ask);
        NotePress(card.Id);
        var press = PressOf(card.Id);
        try
        {
            var woke = await _api.WakeCardAgent(url, body, cancellationToken).ConfigureAwait(true);
            if (woke.IsError)
            {
                return await RefusedStart(card, body, press, woke.Error).ConfigureAwait(true);
            }

            Started(card, body, press, woke.Value);
            card.FinishStarting();   // the wake answered: the reads below may be slow
            DetailChatChanged();
            await Refresh(url, cancellationToken).ConfigureAwait(true);
            await LoadReplies(cancellationToken).ConfigureAwait(true);
            return null;
        }
        finally
        {
            card.FinishStarting();
            DetailChatChanged();
            RecomputeStripMetrics();
        }
    }

    private RailPress PressOf(string card)
    {
        if (!string.Equals(_replyCard, card, StringComparison.Ordinal))
        {
            return new RailPress(_showDetailProperties, -1, Session: null, Seen: null);
        }

        var seat = _replyDetail?.Agent;
        return new RailPress(_showDetailProperties, seat?.Generation ?? -1, seat?.Session, seat is null ? null : MarkOf(seat));
    }

    private async Task<Error> RefusedStart(BoardCardViewModel card, CardWakeBody body, RailPress press, Error error)
    {
        var refused = StartRefused(body, press, error);
        // why: the seat this refusal speaks of is the one the next read brings, so that read doesn't take the note away
        NotePressNote(card, press, overNext: string.Equals(error.Code, SeatChangedCode, StringComparison.Ordinal));
        // why: the line under the button names the list, so it waits to know there is one
        return string.Equals(refused.Code, NeedsRepoCode, StringComparison.Ordinal) && !await OfferRepos(card.Id).ConfigureAwait(true)
            ? new Error(Labels.NoRepoToChooseCode, refused.Kind, refused.Message)
            : refused;
    }

    private CardWakeBody StartRequest(string card, CardStartAsk ask)
    {
        var say = ask.Say;
        var repo = _repoChoices.GetValueOrDefault(card);
        var agent = ask.Agent ?? (string.Equals(_replyCard, card, StringComparison.Ordinal) ? OfferTo(card).Named : null);
        return _unsureStarts.TryGetValue(card, out var sent) && string.Equals(sent.Body.Repo, repo, StringComparison.Ordinal) && string.Equals(sent.Body.Provider, agent, StringComparison.Ordinal) && (say.Length == 0 || string.Equals(sent.Body.Text, say, StringComparison.Ordinal))
            ? sent.Body
            : new CardWakeBody(Guid.NewGuid().ToString("D"), card, say, "owner", ExpectSeat: agent is null ? null : SeatNumber(card), Repo: repo, Provider: agent);
    }

    // the number of the seat the person sees; a card that was just added has had no agent, so its seat is 0 before it is read
    private long SeatNumber(string card) => string.Equals(_replyCard, card, StringComparison.Ordinal) ? _replyDetail?.Agent?.Generation ?? 0 : 0;

    // why: a refusal may keep the message (SND-WAKE-001), and a lost answer or a store outage says nothing either way, so only a
    // refusal that says nothing was kept ends the id
    private Error StartRefused(CardWakeBody body, RailPress press, Error error)
    {
        RailRefused?.Invoke(this, EventArgs.Empty);
        Keep(body, press, KeptRefusal.Of(error) != false && !_nothingKept.Contains(error.Code, StringComparer.Ordinal));
        return error;
    }

    // why: once the seat shows a launch the press didn't see, the kept id has become something: asked again, it only repeats the old answer
    private void DropSeenStarts()
    {
        if (_replyCard is { } card && _unsureStarts.TryGetValue(card, out var sent) && _replyDetail?.Agent is { } seat
            && ((seat.Session is { } session && !string.Equals(session, sent.Session, StringComparison.Ordinal))
                || (sent.Generation >= 0 && seat.Generation > sent.Generation)))
        {
            _ = _unsureStarts.Remove(card);
        }
    }

    private void Keep(CardWakeBody body, RailPress press, bool unsure)
    {
        if (unsure)
        {
            _unsureStarts[body.Card] = (body, press.Generation, press.Session);
        }
        else
        {
            _ = _unsureStarts.Remove(body.Card);
        }
    }

    private void Started(BoardCardViewModel card, CardWakeBody body, RailPress press, CardWakeResult woke)
    {
        var arrived = _takenOutcomes.Contains(woke.Outcome, StringComparer.Ordinal);
        var cancelled = string.Equals(woke.Outcome, "cancelled", StringComparison.Ordinal);
        Keep(body, press, !arrived && !cancelled);
        if (cancelled)
        {
            // why: not StartResult, which would take the Start button away
            card.SayStartCancelled();
            NotePressNote(card, press);
        }

        SayTaken(card, press, woke.Outcome, StartLineFor(body, woke));
        if (arrived)
        {
            card.AgentEnded = false;
            AttachWoken(card, woke.Session, press.Tab);
        }

        RailChanged();
    }
}
