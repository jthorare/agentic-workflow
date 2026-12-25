namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Whom a typed reply was typed for (<see cref="BoardHubViewModel"/>, continued; the rule is <see cref="ReplyAim"/>).</summary>
internal sealed partial class BoardHubViewModel
{
    private const string AnotherQuestion = "Another question waits on this card now. Check your text before you send it.";
    private const string PressAgain = "Not sent yet. Another agent works on this card now. Press Send again to send your text to it.";
    private const string PressAgainQuestion = "Not sent yet. Another question waits on this card now. Press Send again to answer it with your text.";

    private readonly Dictionary<string, ReplyAim> _replyAims = new(StringComparer.Ordinal);   // by card

    // the note says what became of a pressed choice, so the box's warning waits, but only while the destination is the one read after that send
    private (bool Said, string? At) _choice;

    // a read without a destination (busy, uncertain, unavailable, a question with choices alone) is no change by itself
    private string? ReplyDestination => ShowReplyInput && _replyDetail?.Reply is { } reply && string.Equals(reply.Availability, "ready", StringComparison.Ordinal) ? reply.Target : null;

    // why: a warning about the box only while the box is there; a question with choices alone hides it
    private string? ReplyWarning
    {
        get
        {
            var note = ReplyNote.Length > 0 ? ReplyNote : null;
            if (!ShowReplyInput || (note is not null && ChoiceSpeaks) || _replyCard is not { } card)
            {
                return note;
            }

            var aim = AimOf(card);
            if (aim.IsForAnother(ReplyDestination))
            {
                return HasReplyQuestion ? AnotherQuestion : ReplyAim.AnotherAgent;
            }

            return note ?? SecondPress(aim);
        }
    }

    private bool ChoiceSpeaks => _choice.Said && (_replySending || string.Equals(_choice.At, ReplyDestination, StringComparison.Ordinal));

    // only while Send can run: a note, such as why the replies didn't load, says more
    private string? SecondPress(ReplyAim aim)
    {
        var ask = HasReplyQuestion ? PressAgainQuestion : PressAgain;
        return aim.AsksAgain && ReplyDestination is not null ? ask : null;
    }

    private ReplyAim AimOf(string card)
    {
        if (!_replyAims.TryGetValue(card, out var aim))
        {
            _replyAims[card] = aim = new ReplyAim();
        }

        return aim;
    }

    private bool HasDraft(string card) => !string.IsNullOrEmpty(_replyDrafts.GetValueOrDefault(card));

    // the first press after a change only takes the new destination, so the person reads who gets the text
    private bool AcceptsAnother()
    {
        if (_replyCard is not { } card || ReplyDestination is not { } now || !AimOf(card).IsForAnother(now))
        {
            return false;
        }

        AimOf(card).Accept(now);
        (ReplyNote, _noteAbout) = (string.Empty, null);
        ReplyChanged();
        return true;
    }
}
