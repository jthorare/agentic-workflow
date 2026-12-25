using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Taking a waiting reply back.</summary>
internal sealed partial class CardTalk
{
    // why: the answer to these got lost. Until Sindri says more, a gap in a read proves nothing about them.
    private readonly HashSet<string> _asked = new(StringComparer.Ordinal);
    // why: "already sent" also answers for a released reply. The time is since when a read names it nowhere.
    private readonly Dictionary<string, DateTimeOffset> _going = new(StringComparer.Ordinal);
    private readonly HashSet<string> _back = new(StringComparer.Ordinal);

    private bool StaysListed(string id) => _asked.Contains(id) || _going.ContainsKey(id);

    private Task<Result<CardWakeCancelResult>> Cancel(string id) => _api.CancelCardWake(_address(), new CardWakeCancelBody(id), CancellationToken.None);

    private async Task TakeBack(string id)
    {
        if (Listed.FirstOrDefault(w => Is(w.ReplyId, id)) is not { } entry || !IsSafe(entry))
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
        if (_back.Contains(id))
        {
            return;
        }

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
                Back(entry, answer.Value.Text);
            }
            else
            {
                Note = CardLabels.Unknown;
            }
        }
        else if (Is(answer.Error.Code, "SND-WAKE-013"))
        {
            _going[id] = DateTimeOffset.MaxValue;
            Note = CardLabels.OnItsWay;
        }
        else
        {
            Note = CardLabels.NotTakenBack(BoardText.Clean(answer.Error.Message));
        }
    }

    // A delivered reply shows in the history within a moment. One that stays on no list was released, so the row goes and its text comes back.
    private void FollowGoing(HashSet<string> arrived, string[] open, CardReplyPlace place)
    {
        foreach (var (id, since) in _going.ToArray())
        {
            if (arrived.Contains(id) || Is(place.Pending, id))
            {
                _ = _going.Remove(id);
            }
            else if (open.Contains(id, StringComparer.Ordinal))
            {
                _going[id] = DateTimeOffset.MaxValue;
            }
            else if (since == DateTimeOffset.MaxValue)
            {
                _going[id] = _clock.GetUtcNow() + _unnamed;
            }
            else if (since <= _clock.GetUtcNow())
            {
                _ = _going.Remove(id);
                Forget(id);
                Freed(id);
            }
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
    private void Back(CardReplyWaitingView entry, string? whole)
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
        else
        {
            Offer(entry, whole is { Length: > 0 } ? whole : entry.Text);
        }

        Note = CardLabels.TookBack;
        ShowsBox = ShowsBox || Draft.Length > 0;
        Draw();
    }
}
