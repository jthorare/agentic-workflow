using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// A text whose fate isn't known keeps its first id and its first route until an answer settles it: a wake stays a wake and a reply stays a reply, whatever
/// the card's seat says by then. So a second tap can never send the same text a second time under another id.
/// </summary>
internal sealed partial class CardTalk
{
    private readonly Dictionary<string, CardWakeBody> _woken = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CardReplyBody> _replied = new(StringComparer.Ordinal);

    // The tries whose answer got lost: a later refusal that can't tell says nothing about them.
    private readonly HashSet<string> _unanswered = new(StringComparer.Ordinal);

    // Remembers the first request of a reply and where it was meant to go.
    private CardReplyBody First(CardReplyBody body)
    {
        _meant[body.ReplyId] = body.ExpectedTarget;
        _ = _replied.TryAdd(body.ReplyId, body);
        return body;
    }

    // The same try again, when the box holds a text of unknown fate that the page would now send another way. Never to a seat this app doesn't know.
    private Func<Task>? Again()
    {
        if (Seat.IsUnknown || _try.Pending(Draft) is not { } id)
        {
            return null;
        }

        if (_woken.TryGetValue(id, out var wake))
        {
            return () => Wake(wake);
        }

        return Seat.Wakes && _replied.TryGetValue(id, out var reply) ? () => ReplyAgain(reply) : null;
    }

    private Task Press()
    {
        foreach (var settled in _woken.Keys.Concat(_replied.Keys).Where(id => !_try.Holds(id)).ToArray())
        {
            _ = _woken.Remove(settled);
            _ = _replied.Remove(settled);
            _ = _unanswered.Remove(settled);
        }

        ForgetTaps();
        return IsSending ? Task.CompletedTask : Again() is { } again ? again() : Seat.Wakes ? Wake() : Deliver();
    }

    // why: this request is the first one again, byte for byte, so it can't fail a check that Sindri makes before it looks the id up: the first passed them.
    // Sindri found no such id, then (ReplyToCardService, CardReplyTargets, ReplyMutation), so its "invalid input" (SND-CLI-003) says that the first try never arrived:
    // no agent runs, the target or the card changed, another reply is on its way. The id is settled, the text stays, and the next tap asks before
    // it goes the card's new way. Not "reply_conflict": the same id is being saved right now, so its fate is open. Any other code keeps the id.
    private static bool IsGone(Result<CardReplyResult> sent) =>
        sent.IsError && Is(sent.Error.Code, "SND-CLI-003") && !sent.Error.Message.StartsWith("reply_conflict", StringComparison.Ordinal);

    private async Task ReplyAgain(CardReplyBody first)
    {
        _ = _try.For(first.Text, first.ExpectedTarget);
        (Note, IsSending) = (null, true);
        try
        {
            var sent = await _api.ReplyToCard(_address(), _card, first, CancellationToken.None).ConfigureAwait(true);
            if (IsGone(sent))
            {
                _try.Settle(first.ReplyId);
                Note = CardLabels.NotSent(sent.Error.Code, BoardText.Clean(sent.Error.Message));
            }
            else if (_try.Holds(first.ReplyId))
            {
                Settle(sent, first.ReplyId, first.Text);
            }

            await Read().ConfigureAwait(true);
            if (!sent.IsError && Is(sent.Value.Outcome, "uncertain") && !CanRelease)
            {
                Note ??= CardLabels.Uncertain;
            }
        }
        finally
        {
            IsSending = false;
            Store();
        }
    }
}
