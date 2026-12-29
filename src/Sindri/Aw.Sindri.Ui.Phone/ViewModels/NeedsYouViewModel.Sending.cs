namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>What a card says while an answer is on its way.</content>
internal sealed partial class NeedsYouViewModel
{
    private readonly Dictionary<string, TapNote> _going = new(StringComparer.Ordinal);
    private string? _sending;   // the row whose answer is on its way; one at a time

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

    // why: the card whose own answer is on its way says that already
    private void SayWait(string row)
    {
        if (!string.Equals(row, _sending, StringComparison.Ordinal))
        {
            Going(row).Text = PhoneLabels.OtherAnswerGoing;
        }
    }

    // why: a tap that had to wait is old once the page was left; an answer that is still on its way is not
    private void DropWaits()
    {
        foreach (var (row, line) in _going)
        {
            if (!string.Equals(row, _sending, StringComparison.Ordinal))
            {
                line.Text = null;
            }
        }
    }

    private void SendingDone()
    {
        _sending = null;
        DropWaits();

        // why: the cards under a line that goes move up. A tap the moved list refused put its line up and down again before anything was drawn.
        if (!string.Equals(Refused.Text, PhoneLabels.ListMoved, StringComparison.Ordinal))
        {
            _list.Grew();
        }
    }
}
