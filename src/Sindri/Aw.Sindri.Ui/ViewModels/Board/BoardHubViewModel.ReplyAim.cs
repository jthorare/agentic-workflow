namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Whom a typed reply was typed for (<see cref="BoardHubViewModel"/>, continued): text never goes to an agent or question the person has not seen (issue 5942).</summary>
internal sealed partial class BoardHubViewModel
{
    private const string AnotherAgent = "Another agent works on this card now. Check your text before you send it.";
    private const string AnotherQuestion = "Another question waits on this card now. Check your text before you send it.";
    private const string PressAgain = "Not sent yet. Another agent works on this card now. Press Send again to send your text to it.";
    private const string PressAgainQuestion = "Not sent yet. Another question waits on this card now. Press Send again to answer it with your text.";

    private readonly Dictionary<string, string> _replyAims = new(StringComparer.Ordinal);   // card -> the destination its draft was typed for
    private string? _replySeen;   // the last destination this card's box showed

    // a read without a destination (busy, uncertain, unavailable) is no change by itself
    private string? ReplyDestination => _replyDetail?.Reply is { } reply && string.Equals(reply.Availability, "ready", StringComparison.Ordinal) ? reply.Target : null;

    private bool IsReplyForAnother => _replyCard is { } card && _replyAims.GetValueOrDefault(card) is { } meant && ReplyDestination is { } now && !string.Equals(meant, now, StringComparison.Ordinal);

    private string AnotherText => HasReplyQuestion ? AnotherQuestion : AnotherAgent;

    private void AimReply(string card)
    {
        if (string.IsNullOrEmpty(_replyDrafts.GetValueOrDefault(card)))
        {
            _ = _replyAims.Remove(card);
        }
        else if (_replySeen is { } seen)
        {
            _ = _replyAims.TryAdd(card, seen);
        }
    }

    // the first press after a change only takes the new destination, so the person reads who gets the text
    private bool AcceptsAnother()
    {
        if (!IsReplyForAnother || _replyCard is not { } card || ReplyDestination is not { } now)
        {
            return false;
        }

        _replyAims[card] = now;
        (ReplyNote, _noteAbout) = (HasReplyQuestion ? PressAgainQuestion : PressAgain, null);
        ReplyChanged();
        return true;
    }
}
