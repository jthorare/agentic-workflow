using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The card's own agent: where the seat says "wake", Sindri wakes or starts it with the typed text (docs/teams/linux/seams.md section 1).</summary>
internal sealed partial class CardTalk
{
    // Under this word a text keeps its id, whatever the seat's number is by then.
    private const string ToMate = "wake";

    // why: Sindri answered "not built" to a wake, so its seat promised too much for this text. It is forgotten when a text is accepted, when the box is
    // emptied, and when a read shows that the reply call can't take text either, as while the card's run asks a question.
    private bool _wakeOff;

    private static readonly string[] _liveStates = ["starting", "working", "asking", "idle"];

    /// <summary>Gets the session of the agent that sits on the card now, as the seat names it, or null.</summary>
    internal string? SeatSession => _read?.Agent is { } agent && _liveStates.Contains(agent.State, StringComparer.Ordinal) ? agent.Session : null;

    // why: a "not built" answer moves the text to the reply call only while that call can take it. Where it can't, the seat stays, so Send is never
    // turned off by one refusal: the next tap asks Sindri again.
    private CardSeat Seat => SeatOf(_read);

    private CardSeat SeatOf(CardReplyDetailView? read) => new(_wakeOff && new CardReplyPlace(read?.Reply).TakesText ? null : read?.Agent);

    private bool TakesText => Seat.Wakes || (!Seat.Blocks && Place.TakesText);

    private bool HasBox => Seat.Wakes || (!Seat.Blocks && Place.HasBox);

    // Whom the box's text would go to now: the seat with its number where Sindri wakes, else where a reply goes. A new number is another agent, because
    // the seat doesn't tell whether a new session goes on with the same conversation.
    private string? Aimed => Seat.Wakes ? "seat:" + Seat.Generation.ToString(CultureInfo.InvariantCulture) : Seat.Blocks ? null : Place.Destination;

    // Send goes back to the wake call. That moves where the text goes but not the agent, so what was typed for the reply call's target stays for this agent.
    private void ForgetNotBuilt()
    {
        if (!_wakeOff)
        {
            return;
        }

        var same = !IsForAnother;
        _wakeOff = false;
        _aim.Shows(Aimed, Draft.Length > 0);
        if (same && Draft.Length > 0 && Aimed is { } aimed)
        {
            _aim.GivesBack(aimed);
        }
    }

    // The messages of the seat join the waiting replies, so they show, count as taken and can be taken back in one place.
    private CardReplyDetailView Seated(CardReplyDetailView read)
    {
        _wakeOff &= new CardReplyPlace(read.Reply).TakesText;
        var reply = read.Reply ?? new();
        var listed = (reply.Waiting ?? []).Select(static w => w.ReplyId).ToHashSet(StringComparer.Ordinal);
        CardSeatWaitingView[] more = [.. SeatOf(read).Waiting.Where(w => !listed.Contains(w.RequestId))];
        return more.Length == 0 ? read : read with { Reply = reply with { Waiting = [.. reply.Waiting ?? [], .. more.Select(static w => new CardReplyWaitingView(w.RequestId, string.Empty, FirstPart(w.Text), w.Source))] } };
    }

    // why: a row takes a text of this length as cut
    private static string FirstPart(string text) => text.Length <= Start ? text : text[..(char.IsHighSurrogate(text[Start - 1]) ? Start - 1 : Start)];

    private Task Wake()
    {
        if (!CanSend || Aimed is not { } aimed)
        {
            return Task.CompletedTask;
        }

        if (IsForAnother)
        {
            AskAgain(aimed);
            Status = Seat.Status() ?? Status;
            return Task.CompletedTask;
        }

        // The seat's number is the one the text was typed for: any other one has just asked for a second tap.
        var id = _try.For(Draft, ToMate);
        _meant[id] = aimed;
        return Wake(_woken[id] = new CardWakeBody(id, _card, Draft, "phone", Seat.Generation));
    }

    // The first try and every try after it: the same request, so Sindri answers where the message stands and sends nothing twice.
    private async Task Wake(CardWakeBody body)
    {
        _ = _try.For(body.Text, ToMate);
        (Note, IsSending) = (null, true);
        try
        {
            var woke = await _api.WakeCardAgent(_address(), body, CancellationToken.None).ConfigureAwait(true);
            if (_try.Holds(body.RequestId))
            {
                Woke(woke, body.RequestId, body.Text);
            }

            await Read().ConfigureAwait(true);
        }
        finally
        {
            IsSending = false;
        }
    }

    // A read may have found the text among the waiting ones while its answer was on the way. Then this isn't asked.
    private void Woke(Result<CardWakeResult> woke, string id, string text)
    {
        if (woke.IsError)
        {
            NotWoken(woke.Error, id, text);
            return;
        }

        switch (woke.Value.Outcome)
        {
            case "resumed" or "started" or "answered":
                _try.Settle(id);
                Arrived(text, CardMateWords.Taken(woke.Value));
                break;
            case "uncertain":
                // Nobody knows whether it arrived. The text and its id stay, so the same tap again asks Sindri and sends nothing new.
                Doubt(id);
                Note = CardLabels.Uncertain;
                break;
            case "delivered" or "queued":
                Settle(new CardReplyResult(id, woke.Value.Outcome, woke.Value.Note), id, text);
                Note = BoardText.Clean(woke.Value.Warning) is { Length: > 0 } warning ? $"{Note} {warning}".Trim() : Note;
                break;
            default:
                Settle(new CardReplyResult(id, woke.Value.Outcome, woke.Value.Note), id, text);
                Doubt(id);
                break;
        }
    }

    // An answer that proves nothing, such as "uncertain" or an outcome this app doesn't know: a later refusal that can't tell says nothing about this try.
    private void Doubt(string id)
    {
        if (_try.Holds(id))
        {
            _ = _unanswered.Add(id);
        }
    }

    // why: the refusal says whether Sindri holds the message. Its code only picks the sentence, except three: Sindri always holds a message for an agent
    // it can't type into, an id that belongs to another request is never used again, and a Sindri that wakes nobody took nothing.
    private void NotWoken(Error error, string id, string text)
    {
        if (IsLost(error))
        {
            _ = _unanswered.Add(id);
            Note = CardLabels.NoAnswer;
            return;
        }

        var (code, detail) = (error.Code, BoardText.Clean(error.Message));
        _wakeOff |= Is(code, CardMateWords.NotBuilt);
        var kept = Is(code, "SND-WAKE-001") ? true : Is(code, "SND-WAKE-005") || Is(code, CardMateWords.NotBuilt) ? false : KeptRefusal.Of(error);
        switch (kept)
        {
            case true:
                Queued(id, text, note: null);
                Note = CardMateWords.Held(code, detail);
                break;
            case false:
                _try.Settle(id);
                _ = _unanswered.Remove(id);
                Note = CardMateWords.NotSent(code, detail);
                break;
            default:
                // Sindri couldn't look, so the text keeps its id. Only a first try is known not to have arrived.
                Note = _unanswered.Contains(id) ? CardMateWords.Unsure(code, detail) : CardMateWords.NotSent(code, detail);
                break;
        }
    }
}
