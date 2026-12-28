using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>What the box keeps over a restart: the draft, and each send that isn't settled, written before it goes.</content>
internal sealed partial class CardTalk
{
    private ICardMemory? _memory;

    // why: the memory is set last, so putting the draft back writes nothing
    private void Restore(ICardMemory? memory)
    {
        if (memory?.Load() is { } kept)
        {
            foreach (var sent in kept.Tries)
            {
                _try.Restore(sent.Id, sent.Text, sent.Target);
                _meant[sent.Id] = sent.Meant;
                _ = _unanswered.Add(sent.Id);
                if (sent.Version is { } version)
                {
                    _replied[sent.Id] = new CardReplyBody(sent.Id, sent.Text, version, sent.Target, CardReplyTry.Accepts);
                }
                else
                {
                    _woken[sent.Id] = new CardWakeBody(sent.Id, _card, sent.Text, "phone", sent.Seat);
                }
            }

            // why: offline after a restart no read draws the box, and a text that nobody sees is as good as lost
            _aim.Shows(destination: null, typed: false);
            Draft = kept.Draft;
            ShowsBox = Draft.Length > 0;
            if (Draft.Length > 0 && kept.TypedFor is { } meant)
            {
                _aim.GivesBack(meant);
            }

            Note = _try.Pending(Draft) is null ? null : CardLabels.NoAnswer;
        }

        _memory = memory;
    }

    /// <summary>Stops writing: the tab is gone, and an answer that comes late no longer owns what is kept.</summary>
    internal void LetGo() => _memory = null;

    private void Store() => _memory?.Save(new KeptCard(
        Draft,
        _aim.TypedFor,
        [
            .. _replied.Values.Where(r => _try.Holds(r.ReplyId))
                .Select(r => new KeptCardTry(r.ReplyId, r.Text, r.ExpectedTarget, _meant.GetValueOrDefault(r.ReplyId, r.ExpectedTarget), Version: r.ExpectedVersion)),
            .. _woken.Values.Where(w => _try.Holds(w.RequestId))
                .Select(w => new KeptCardTry(w.RequestId, w.Text, ToMate, _meant.GetValueOrDefault(w.RequestId, ToMate), Seat: w.ExpectSeat)),
        ]));
}
