using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Taking a waiting reply back.</summary>
internal sealed partial class CardTalk
{
    // why: the answer to these got lost. Until Sindri says more, a gap in a read proves nothing about them.
    private readonly HashSet<string> _asked = new(StringComparer.Ordinal);
    private readonly HashSet<string> _going = new(StringComparer.Ordinal);
    private readonly HashSet<string> _back = new(StringComparer.Ordinal);

    private bool StaysListed(string id) => _asked.Contains(id) || _going.Contains(id);

    private Task<Result<CardWakeCancelResult>> Cancel(string id) => _api.CancelCardWake(_address(), new CardWakeCancelBody(id), CancellationToken.None);

    private async Task TakeBack(string id)
    {
        if (Listed.FirstOrDefault(w => Is(w.ReplyId, id)) is not { } entry)
        {
            return;
        }

        Note = null;
        Ruled(entry, await Cancel(id).ConfigureAwait(true));
        await Read().ConfigureAwait(true);
    }

    private void Ruled(CardReplyWaitingView entry, Result<CardWakeCancelResult> answer)
    {
        var id = entry.ReplyId;
        if (answer.IsError && IsLost(answer.Error))
        {
            _ = _asked.Add(id);
            Note = CardLabels.TakeBackNoAnswer;
            return;
        }

        _ = _asked.Remove(id);
        if (!answer.IsError)
        {
            if (Is(answer.Value.Outcome, "cancelled"))
            {
                Back(entry);
            }
            else
            {
                Note = CardLabels.Unknown;
            }
        }
        else if (Is(answer.Error.Code, "SND-WAKE-013"))
        {
            _ = _going.Add(id);
            Note = CardLabels.OnItsWay;
        }
        else
        {
            Note = CardLabels.NotTakenBack(BoardText.Clean(answer.Error.Message));
        }
    }

    // why: a read names a lost take back that didn't happen. One that names it nowhere can't tell "taken back" from "delivered, history behind",
    // so Sindri is asked again. That is safe: it sends no message, and a message taken back already answers the same.
    private async Task Confirm(CardReplyDetailView read)
    {
        foreach (var id in _asked.ToArray())
        {
            if ((read.Reply?.Waiting ?? []).Any(w => Is(w.ReplyId, id)))
            {
                Decided(CardLabels.StillWaits);
            }
            else if ((read.Replies ?? []).Any(r => Is(r.ReplyId, id)) || Is(read.Reply?.PendingReplyId, id))
            {
                _ = _asked.Remove(id);
                Decided(CardLabels.OnItsWay);
            }
            else if (Listed.FirstOrDefault(w => Is(w.ReplyId, id)) is { } entry)
            {
                Ruled(entry, await Cancel(id).ConfigureAwait(true));
            }
        }
    }

    private void Decided(string note) => Note = Is(Note, CardLabels.TakeBackNoAnswer) ? note : Note;

    // why: two answers can say "taken back" for one reply, and its text comes back once
    private void Back(CardReplyWaitingView entry)
    {
        var id = entry.ReplyId;
        if (!_back.Add(id))
        {
            return;
        }

        var own = _queued.Remove(id, out var queued) ? queued : _try.Text(id);
        _try.Settle(id);
        _ = _going.Remove(id);
        NoDoubt(id);
        Forget(id);
        if (own is not null)
        {
            GiveBack(own, id);
        }
        else if (entry.Text.Length > 0)
        {
            Offer(entry);
        }

        Note = CardLabels.TookBack;
        ShowsBox = ShowsBox || Draft.Length > 0;
        Draw();
    }
}
