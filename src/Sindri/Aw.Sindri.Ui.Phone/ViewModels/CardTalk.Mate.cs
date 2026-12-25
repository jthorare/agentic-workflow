using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The card's own agent: where the seat says "wake", Sindri wakes or starts it with the typed text (docs/teams/linux/seams.md section 1).</summary>
internal sealed partial class CardTalk
{
    // Under this word a text keeps its id, whatever the seat's number is by then.
    private const string ToMate = "wake";

    // why: the same request again must name the seat it named first, or Sindri takes it for another request
    private readonly Dictionary<string, long> _expected = new(StringComparer.Ordinal);

    // why: Sindri answered "not built" to a wake, so its seat promised too much. Until the app starts again this page is as it was before the seat.
    private bool _wakeOff;

    private CardSeat Seat => new(_wakeOff ? null : _read?.Agent);

    private bool TakesText => Seat.Wakes || (!Seat.Blocks && Place.TakesText);

    private bool HasBox => Seat.Wakes || (!Seat.Blocks && Place.HasBox);

    // The messages of the seat join the waiting replies, so they show, count as taken and can be taken back in one place.
    private CardReplyDetailView Seated(CardReplyDetailView read)
    {
        var reply = read.Reply ?? new();
        var listed = (reply.Waiting ?? []).Select(static w => w.ReplyId).ToHashSet(StringComparer.Ordinal);
        CardReplyWaitingView[] more = [.. new CardSeat(_wakeOff ? null : read.Agent).Waiting.Where(w => !listed.Contains(w.RequestId)).Select(static w => new CardReplyWaitingView(w.RequestId, string.Empty, FirstPart(w.Text), w.Source))];
        return more.Length == 0 ? read : read with { Reply = reply with { Waiting = [.. reply.Waiting ?? [], .. more] } };
    }

    // why: a row takes a text of this length as cut, and the seat tells the whole text
    private static string FirstPart(string text) => text.Length <= Start ? text : text[..(char.IsHighSurrogate(text[Start - 1]) ? Start - 1 : Start)];

    private async Task Wake()
    {
        if (!CanSend)
        {
            return;
        }

        var text = Draft;
        var id = _try.For(text, ToMate);
        foreach (var settled in _expected.Keys.Where(k => !_try.Holds(k)).ToArray())
        {
            _ = _expected.Remove(settled);
        }

        if (!_expected.TryGetValue(id, out var seat))
        {
            _expected[id] = seat = Seat.Generation;
        }

        (Note, IsSending) = (null, true);
        try
        {
            var woke = await _api.WakeCardAgent(_address(), new CardWakeBody(id, _card, text, "phone", seat), CancellationToken.None).ConfigureAwait(true);
            if (_try.Holds(id))
            {
                Woke(woke, id, text);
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
                Note = CardLabels.Uncertain;
                break;
            default:
                Settle(new CardReplyResult(id, woke.Value.Outcome, woke.Value.Note), id, text);
                break;
        }
    }

    private void NotWoken(Error error, string id, string text)
    {
        if (IsLost(error))
        {
            Note = CardLabels.NoAnswer;
            return;
        }

        if (Is(error.Code, CardMateWords.NoRoom))
        {
            _try.Settle(id);
            Arrived(text, CardMateWords.Kept);
            return;
        }

        _wakeOff |= Is(error.Code, CardMateWords.NotBuilt);
        _try.Refused(ruled: !CardMateWords.MayHaveLanded(error.Code));
        Note = CardMateWords.NotSent(error.Code, BoardText.Clean(error.Message));
    }
}
