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

    private CardWaitingLine Line(CardReplyWaitingView waiting) =>
        new(waiting.ReplyId, CardLabels.Waits(BoardText.Clean(waiting.Note)), TextOf(waiting), SenderOf(waiting.From), IsSafe(waiting), new PhoneCommand(() => TakeBack(waiting.ReplyId)));

    // why: of a reply this phone doesn't hold, a read tells only the start, so one tap could destroy the rest
    private bool IsSafe(CardReplyWaitingView waiting) =>
        _queued.ContainsKey(waiting.ReplyId) || _try.Text(waiting.ReplyId) is not null || (waiting.Text.Length > 0 && !IsCut(waiting.Text));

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
