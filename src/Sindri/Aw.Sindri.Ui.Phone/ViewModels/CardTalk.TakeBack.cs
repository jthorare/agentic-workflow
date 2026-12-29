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

    // the texts of rows that went without a word from Sindri
    private readonly Dictionary<string, string> _unsaid = new(StringComparer.Ordinal);

    /// <summary>Gets what a tap on "Take back" or "Release" is doing until the computer answers, or null. Only that tap sets it: no read does.</summary>
    public string? Doing { get; private set => Set(ref field, value); }

    // One of these at a time: the line is up, so a second tap starts nothing.
    private async Task<T> Saying<T>(CardTap tap, string doing, Func<Task<T>> call)
    {
        Doing = doing;
        tap.Busy = true;
        tap.Say(doing);
        try
        {
            return await call().ConfigureAwait(true);
        }
        finally
        {
            Doing = null;
            tap.Busy = false;
            tap.Say(words: null);
        }
    }

    private bool StaysListed(string id) => _asked.Contains(id) || _going.ContainsKey(id);

    private Task<Result<CardWakeCancelResult>> Cancel(string id) => _api.CancelCardWake(_address(), new CardWakeCancelBody(id), CancellationToken.None);

    private async Task TakeBack(string id)
    {
        if (Doing is not null || Listed.FirstOrDefault(w => Is(w.ReplyId, id)) is not { } entry)
        {
            return;
        }

        Tapped(id);
        Ruled(entry, await Saying(Mark(id), CardLabels.TakingBack, () => Cancel(id)).ConfigureAwait(true));
        await Read().ConfigureAwait(true);
        Mark(id).Show();   // why: the read can move the line, as when the text goes back into the box above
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
            Tell(id, CardLabels.TakeBackNoAnswer);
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
                Tell(id, CardLabels.Unknown);
            }
        }
        else if (Is(answer.Error.Code, "SND-WAKE-013"))
        {
            _going[id] = DateTimeOffset.MaxValue;
            Tell(id, CardLabels.OnItsWay);
        }
        else
        {
            Tell(id, CardLabels.NotTakenBack(BoardText.Clean(answer.Error.Message)));
        }
    }

    // "Already sent" covers delivered, uncertain and released. A row that stays on no list goes, and nothing is claimed about it.
    private void FollowGoing(HashSet<string> arrived, string[] open, CardReplyPlace place)
    {
        ArrivedLate(arrived);
        var now = _clock.GetUtcNow();
        foreach (var (id, since) in _going.ToArray())
        {
            if (arrived.Contains(id) || Is(place.Pending, id))
            {
                _ = _going.Remove(id);
            }
            else if (open.Contains(id, StringComparer.Ordinal) || MayHide(place))
            {
                _going[id] = DateTimeOffset.MaxValue;
            }
            else if (since == DateTimeOffset.MaxValue)
            {
                _going[id] = now + _unnamed;
            }
            else if (since <= now)
            {
                _ = _going.Remove(id);
                GiveUp(id);
            }
        }
    }

    // why: the text goes beside the box and never into it, so one tap can't send it a second time
    private void GiveUp(string id)
    {
        var entry = Listed.FirstOrDefault(w => Is(w.ReplyId, id));
        var own = _queued.Remove(id, out var queued) ? queued : _try.Text(id);
        _try.Settle(id);
        Forget(id);
        if (own is not null)
        {
            Keep(own);
            _unsaid[id] = own;
        }
        else if (entry is { Text.Length: > 0 })
        {
            Offer(entry.Text);
            _unsaid[id] = CardReplyLine.Clean(entry.Text);
        }

        Tell(id, CardLabels.NotKnown);
    }

    // The history can name it after all.
    private void ArrivedLate(HashSet<string> arrived)
    {
        foreach (var (id, text) in _unsaid.Where(pair => arrived.Contains(pair.Key)).ToArray())
        {
            _ = _unsaid.Remove(id);
            Unkeep(text);
            Tell(id, CardLabels.Delivered);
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
                Decided(id, CardLabels.StillWaits);
            }
            else if ((read.Replies ?? []).Any(r => Is(r.ReplyId, id)) || Is(read.Reply?.PendingReplyId, id))
            {
                _ = _asked.Remove(id);
                Decided(id, CardLabels.OnItsWay);
            }
            else if (Listed.FirstOrDefault(w => Is(w.ReplyId, id)) is { } entry)
            {
                Ruled(entry, await Cancel(id).ConfigureAwait(true));
            }
        }
    }

    private void Decided(string id, string note)
    {
        if (Is(Note, CardLabels.TakeBackNoAnswer))
        {
            Tell(id, note);
        }
    }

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
            // why: Sindri stores a text redacted, so its copy stands in only for a text this phone doesn't have
            GiveBack(own, id);
        }
        else
        {
            Offer(whole is { Length: > 0 } ? whole : entry.Text);
        }

        Tell(id, CardLabels.TookBack);
        ShowsBox = ShowsBox || Draft.Length > 0;
        Draw();
    }
}
