using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What a waiting row says.</summary>
internal sealed partial class CardTalk
{
    // Sindri tells the first 80 characters, or 79 where the 80th would split one.
    private const int Start = 80;

    private IEnumerable<CardReplyWaitingView> Listed => _held.Concat(_answered.Select(static a => a.Entry));

    private static bool IsCut(string start) => start.Length >= Start - 1;

    private static bool IsPhone(string from) => from.Length == 0 || Is(from, "phone");

    private CardWaitingLine Line(CardReplyWaitingView waiting)
    {
        // why: only the seat's row tells the time, and its reason says more than the sentence of the reply's row
        var seated = Seat.Waiting.FirstOrDefault(w => Is(w.RequestId, waiting.ReplyId));
        var note = BoardText.Clean(seated?.Note) is { Length: > 0 } why ? why : BoardText.Clean(waiting.Note);
        return new(waiting.ReplyId, CardLabels.Waits(note), TextOf(waiting), SenderOf(waiting.From), IsPhone(waiting.From) || Is(waiting.From, "owner"),
            new PhoneCommand(() => TakeBack(waiting.ReplyId)), SinceOf(seated?.At))
        { Tap = Mark(waiting.ReplyId) };
    }

    // why: a Sindri that lost the time writes the start of 1970
    private string? SinceOf(DateTimeOffset? at) => at is { } since && since > DateTimeOffset.UnixEpoch ? CardLabels.WaitingSince(CardReplyLine.When(since, _clock)) : null;

    // why: what Sindri holds is what goes to the agent, so it wins over what this phone remembers
    private string? TextOf(CardReplyWaitingView waiting)
    {
        if (waiting.Text.Length > 0)
        {
            return BoardText.Clean(waiting.Text) + (IsCut(waiting.Text) ? "…" : string.Empty);
        }

        if (!_queued.TryGetValue(waiting.ReplyId, out var text))
        {
            return null;
        }

        var line = BoardText.Clean(text.Trim().Split('\n')[0]);
        return line.Length <= Start ? line : Cut(line, Start);
    }

    private static string? SenderOf(string from) =>
        IsPhone(from) ? null : Is(from, "owner") ? CardLabels.FromComputer : $"From {BoardText.Clean(from)}";
}
