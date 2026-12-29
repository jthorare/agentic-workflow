namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>What a card says while an answer is on its way.</content>
internal sealed partial class NeedsYouViewModel
{
    private readonly Dictionary<string, TapNote> _going = new(StringComparer.Ordinal);
    private string? _sending;   // the row whose answer is on its way; one at a time
    private bool _taken;   // that answer was taken, and the list is being read again

    // The one line of a row, for every card that row has had. No read sets or clears it.
    private TapNote Going(string row)
    {
        if (!_going.TryGetValue(row, out var line))
        {
            _going[row] = line = new TapNote();
        }

        return line;
    }

    private void SaySending(string row)
    {
        _sending = row;
        Going(row).Text = PhoneLabels.SendingAnswer;
    }

    // why: nothing is on its way once the answer was taken, but the next tap still waits for the new list
    private void Taken(NeedsYouTap tap)
    {
        _list.Answered(tap.Row, tap.Card);
        _taken = true;
        DropWaits();
    }

    // why: the card whose own answer is on its way says that already
    private void SayWait(string row)
    {
        if (_taken)
        {
            Going(row).Text = PhoneLabels.ReadingAfterAnswer;
        }
        else if (!string.Equals(row, _sending, StringComparison.Ordinal))
        {
            Going(row).Text = PhoneLabels.OtherAnswerGoing;
        }
    }

    // why: a tap that had to wait is old once the page was left; an answer that is still on its way is not
    private void DropWaits()
    {
        foreach (var (row, line) in _going)
        {
            if (_taken || !string.Equals(row, _sending, StringComparison.Ordinal))
            {
                line.Text = null;
            }
        }
    }

    private void SendingDone()
    {
        (_sending, _taken) = (null, false);
        DropWaits();

        // why: the cards under a line that goes move up. A tap the moved list refused put its line up and down again before anything was drawn.
        if (!string.Equals(Refused.Text, PhoneLabels.ListMoved, StringComparison.Ordinal))
        {
            _list.Grew();
        }
    }
}
