using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What became of a send, and the replies that wait for the agent.</summary>
internal sealed partial class CardTalk
{
    // A read may have found the reply while its answer was on the way. Then this isn't asked.
    private void Settle(Result<CardReplyResult> sent, string id, string text)
    {
        if (sent.IsError)
        {
            Failed(sent.Error);
        }
        else if (Is(sent.Value.Outcome, "queued"))
        {
            Queued(id, text, sent.Value.Note);
        }
        else if (Is(sent.Value.Outcome, "delivered") || Is(sent.Value.Outcome, "sent"))
        {
            _try.Settle(id);
            Arrived(text, Is(sent.Value.Outcome, "sent") ? CardLabels.Sent : CardLabels.Delivered);
        }
    }

    private void Failed(Error error)
    {
        if (IsLost(error))
        {
            Note = CardLabels.NoAnswer;
            return;
        }

        // why: this id waits with another text, so this one can only go under a new id
        var taken = Is(error.Code, "SND-WAKE-005");
        var why = BoardText.Clean(error.Message);
        _try.Refused(taken || CardLabels.IsRuled(why));
        Note = taken ? CardLabels.TakenId : CardLabels.NotSent(why);
    }

    private void Queued(string id, string text, string? note)
    {
        _try.Settle(id);
        Arrived(text, note: null);

        // why: the next read lists it, but that read can fail
        Hold([.. _held.Where(w => !Is(w.ReplyId, id)), new(id, note ?? string.Empty)]);
    }

    // why: the same sentences keep their drawing, so a read every few seconds moves nothing
    private void Hold(IReadOnlyList<CardReplyWaitingView> held)
    {
        _held = held;
        IReadOnlyList<CardWaitingLine> notes = [.. held.Select(static w => new CardWaitingLine(w.ReplyId, CardLabels.Waits(BoardText.Clean(w.Note)), Text: null))];
        if (!notes.SequenceEqual(Waiting))
        {
            Waiting = notes;
        }
    }

    // What was typed since is another reply, and stays.
    private void Arrived(string text, string? note)
    {
        Note = note;
        Draft = Is(Draft, text) ? string.Empty : Draft;
    }
}
