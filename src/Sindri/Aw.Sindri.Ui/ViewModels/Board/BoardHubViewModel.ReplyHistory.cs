using System.Globalization;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What was said on a card (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>Delivered replies, oldest first.</summary>
    public string ReplyHistoryText => string.Join(Environment.NewLine, SaidReplies.Reverse().Select(static r => string.Create(CultureInfo.InvariantCulture,
        $"{r.At.ToLocalTime():HH:mm}  {(r.Caller.StartsWith("human", StringComparison.Ordinal) ? "You" : BoardText.Clean(r.Caller))}: {BoardText.Clean(r.Text)}")));

    /// <summary>True when there is history to show.</summary>
    public bool HasReplyHistory => !HasLiveTerminal && SaidReplies.Any();

    // a Start or a Resume is an entry with no text, which draws as a blank line
    private IEnumerable<CardReplyRowView> SaidReplies => (_replyDetail?.Replies ?? []).Where(static r => !string.IsNullOrWhiteSpace(r.Text));
}
