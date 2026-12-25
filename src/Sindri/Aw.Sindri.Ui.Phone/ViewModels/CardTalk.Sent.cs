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
                Arrived(text, Is(sent.Value.Outcome, "sent") ? CardLabels.Sent : CardLabels.Delivered);
                break;
            case "cancelled":
                _try.Settle(id);
                _ = _queued.Remove(id);
                GiveBack(text);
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
        _try.Refused(taken || CardLabels.IsRuled(why));
        Note = taken ? CardLabels.TakenId : CardLabels.NotSent(why);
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
        _held = read.Reply?.Waiting ?? [];
        var replies = (read.Replies ?? []).Select(static r => r.ReplyId).ToHashSet(StringComparer.Ordinal);
        string[] open = [.. _held.Select(static w => w.ReplyId), .. read.Reply?.PendingReplyId is { } pending ? [pending] : (string[])[]];
        _ = _answered.RemoveAll(a => replies.Contains(a.Entry.ReplyId) || open.Contains(a.Entry.ReplyId, StringComparer.Ordinal));

        // A send whose answer got lost is named here first.
        foreach (var id in open)
        {
            if (_try.Text(id) is { } text)
            {
                _queued[id] = text;
            }
        }

        foreach (var id in replies)
        {
            _ = _queued.Remove(id);
        }

        Draw();
    }

    // why: a row that stays is not drawn again, so VoiceOver reads each sentence once
    private void Draw()
    {
        var now = _clock.GetUtcNow();
        _ = _answered.RemoveAll(a => a.Until <= now);
        var before = _waiting.Count;
        _waiting.Follow([.. _held.Concat(_answered.Select(static a => a.Entry)).Select(Line)], static l => $"{l.Id}\n{l.Note}\n{l.Text}");
        if (_waiting.Count != before)
        {
            OnChanged(nameof(Waiting));
        }
    }

    private CardWaitingLine Line(CardReplyWaitingView waiting) =>
        new(waiting.ReplyId, CardLabels.Waits(BoardText.Clean(waiting.Note)), _queued.TryGetValue(waiting.ReplyId, out var text) ? FirstLine(text) : null);

    private static string FirstLine(string text) => BoardText.Clean(text.Trim().Split('\n')[0]);

    // What was typed since is another reply, and stays.
    private void Arrived(string text, string? note)
    {
        Note = note;
        Draft = Is(Draft, text) ? string.Empty : Draft;
        Kept = Is(Kept, text) ? null : Kept;
    }

    // Into the empty box, or beside what is typed there.
    private void GiveBack(string text)
    {
        if (Draft.Length == 0)
        {
            Draft = text;
        }
        else if (!Is(Draft, text))
        {
            Kept = text;
        }
    }

    private async Task Free()
    {
        if (_askedRelease is not { } reply)
        {
            return;
        }

        var freed = await _api.ReleaseCardReply(_address(), _card, new CardReplyReleaseBody(reply), CancellationToken.None).ConfigureAwait(true);
        Ask(reply: null);
        if (freed.IsError)
        {
            Note = IsLost(freed.Error) ? CardLabels.ReleaseNoAnswer : CardLabels.NotReleased(BoardText.Clean(freed.Error.Message));
        }
        else
        {
            var text = _queued.Remove(reply, out var queued) ? queued : _try.Text(reply);

            // Sindri takes a released text only under a new id.
            _try.Settle(reply);
            if (text is not null)
            {
                GiveBack(text);
            }

            Note = CardLabels.Released;
        }

        await Read().ConfigureAwait(true);
    }
}
