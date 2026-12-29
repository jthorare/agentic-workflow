using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What became of a send or a release, and the replies that wait for the agent.</summary>
internal sealed partial class CardTalk
{
    // How long the answer to a send speaks for a reply that no read has named yet.
    private static readonly TimeSpan _unnamed = TimeSpan.FromSeconds(15);

    // A read may have found the reply while its answer was on the way. Then this isn't asked.
    private void Settle(Result<CardReplyResult> sent, string id, string text)
    {
        if (sent.IsError)
        {
            Failed(sent.Error);
            return;
        }

        switch (sent.Value.Outcome)
        {
            case "queued":
                Queued(id, text, sent.Value.Note);
                break;
            case "delivered" or "sent":
                _try.Settle(id);
                NoDoubt(id);
                _ = _queued.Remove(id);
                Arrived(text, Is(sent.Value.Outcome, "sent") ? CardLabels.Sent : CardLabels.Delivered);
                break;
            case "cancelled":
                _try.Settle(id);
                _ = _queued.Remove(id);
                Forget(id);
                GiveBack(text, id);
                Note = CardLabels.TakenBack;
                break;
            case "uncertain":
                // The read that follows says what a person can do about it.
                break;
            default:
                Note = CardLabels.Unknown;
                break;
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
        _try.Refused(taken || CardLabels.IsRuled(error.Code, why));
        Note = taken ? CardLabels.TakenId : CardLabels.NotSent(error.Code, why);
    }

    private void Queued(string id, string text, string? note)
    {
        _try.Settle(id);
        Arrived(text, note: null);
        _queued[id] = text;

        // why: the next read should name it, but that read can fail or come too early
        _ = _answered.RemoveAll(a => Is(a.Entry.ReplyId, id));
        if (!_held.Any(w => Is(w.ReplyId, id)))
        {
            _answered.Add((new(id, note ?? string.Empty), _clock.GetUtcNow() + _unnamed));
        }

        Draw();
    }

    private void Hold(CardReplyDetailView read)
    {
        var place = new CardReplyPlace(read.Reply);
        // why: a read that was asked before a take back can still list it, and a taken back reply never waits again
        CardReplyWaitingView[] waiting = [.. (read.Reply?.Waiting ?? []).Where(w => !_back.Contains(w.ReplyId))];
        var arrived = (read.Replies ?? []).Select(static r => r.ReplyId).ToHashSet(StringComparer.Ordinal);
        string[] open = [.. waiting.Select(static w => w.ReplyId), .. place.Pending is { } pending ? [pending] : (string[])[]];
        LetGo(arrived, open, place);
        FollowGoing(arrived, open, place);
        Rows(waiting, arrived, place);
        Remember(open, arrived);
        Draw();
    }

    // why: Sindri couldn't tell what became of it, and now names it nowhere, so it was released: here with the answer lost, or on another device
    private void LetGo(HashSet<string> arrived, string[] open, CardReplyPlace place)
    {
        if (_unsure is { } unsure && !arrived.Contains(unsure) && !open.Contains(unsure, StringComparer.Ordinal))
        {
            if (MayHide(place))
            {
                return;
            }

            Freed(unsure, CardLabels.Unlisted);
            Forget(unsure);
        }

        _unsure = place.CanRelease ? place.Pending : null;
    }

    // why: Sindri names one pending reply, so another one can hide the reply that is asked about
    private static bool MayHide(CardReplyPlace place) => place.Pending is not null;

    private void NoDoubt(string id) => _unsure = Is(_unsure, id) ? null : _unsure;

    // A send whose answer got lost is named among the open ones first.
    private void Remember(string[] open, HashSet<string> arrived)
    {
        foreach (var id in open)
        {
            if (_try.Text(id) is { } text)
            {
                _queued[id] = text;
            }
        }

        foreach (var id in arrived)
        {
            _ = _queued.Remove(id);
        }
    }

    // why: a delivered reply leaves the waiting list before the history names it, so its row stays a moment. Without it the person may type it again.
    private void Rows(IReadOnlyList<CardReplyWaitingView> waiting, HashSet<string> arrived, CardReplyPlace place)
    {
        var pending = place.Pending ?? string.Empty;
        var sending = place.IsBusy ? pending : string.Empty;
        var listed = waiting.Select(static w => w.ReplyId).ToHashSet(StringComparer.Ordinal);
        CardReplyWaitingView[] onItsWay = [.. _held.Concat(_answered.Select(static a => a.Entry)).Where(w => Is(w.ReplyId, sending) && !listed.Contains(w.ReplyId))];
        var until = _clock.GetUtcNow() + _unnamed;
        var left = _held.Where(w => !listed.Contains(w.ReplyId) && !arrived.Contains(w.ReplyId) && !Is(w.ReplyId, pending));
        _ = _answered.RemoveAll(a => arrived.Contains(a.Entry.ReplyId) || listed.Contains(a.Entry.ReplyId) || Is(a.Entry.ReplyId, pending));
        _answered.AddRange([.. left.Select(w => (w, until))]);
        _held = [.. waiting, .. onItsWay];
    }

    private void Forget(string id)
    {
        _held = [.. _held.Where(w => !Is(w.ReplyId, id))];
        _ = _answered.RemoveAll(a => Is(a.Entry.ReplyId, id));
    }

    // Sindri takes a released text only under a new id.
    private void Freed(string id, string note)
    {
        var text = _queued.Remove(id, out var queued) ? queued : _try.Text(id);
        _try.Settle(id);
        if (text is not null)
        {
            GiveBack(text, id);
        }

        if (text is not null || Is(Note, CardLabels.ReleaseNoAnswer))
        {
            Note = note;
        }
    }

    // two replies of the same text, or of none, would have "Take back" buttons of one name
    private static IEnumerable<CardWaitingLine> Numbered(IEnumerable<CardWaitingLine> lines)
    {
        var all = lines.ToList();
        return all.Select((line, at) => all.Count(l => Is(l.Text ?? string.Empty, line.Text ?? string.Empty)) is > 1
            ? line with { Number = all.Take(at + 1).Count(l => Is(l.Text ?? string.Empty, line.Text ?? string.Empty)) }
            : line);
    }

    // why: a row that stays is not drawn again, so VoiceOver reads each sentence once
    private void Draw()
    {
        var now = _clock.GetUtcNow();
        _ = _answered.RemoveAll(a => a.Until <= now && !StaysListed(a.Entry.ReplyId));
        var before = _waiting.Count;
        var listed = Listed.ToList();
        _waiting.Follow(
            [.. Numbered(listed.Select(Line))],
            static l => string.Create(CultureInfo.InvariantCulture, $"{l.Id}\n{l.Note}\n{l.Text}\n{l.From}\n{l.CanTakeBack}\n{l.Since}\n{l.Number}"));
        if (_waiting.Count != before)
        {
            OnChanged(nameof(Waiting));
        }
    }

    // What was typed since is another reply, and stays.
    private void Arrived(string text, string? note)
    {
        Note = note;
        Draft = Is(Draft, text) ? string.Empty : Draft;
        Unkeep(text);
    }

    private async Task Free()
    {
        if (Doing is not null || _askedRelease is not { } reply)
        {
            return;
        }

        var freed = await Saying(CardLabels.Releasing, () => _api.ReleaseCardReply(_address(), _card, new CardReplyReleaseBody(reply), CancellationToken.None)).ConfigureAwait(true);
        Ask(reply: null);
        if (freed.IsError)
        {
            Note = IsLost(freed.Error) ? CardLabels.ReleaseNoAnswer : CardLabels.NotReleased(BoardText.Clean(freed.Error.Message));
        }
        else
        {
            Freed(reply, CardLabels.Released);
            Forget(reply);
            NoDoubt(reply);
            Note = CardLabels.Released;
        }

        await Read().ConfigureAwait(true);
    }
}
