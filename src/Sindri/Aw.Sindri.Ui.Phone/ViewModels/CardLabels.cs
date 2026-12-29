using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The words of a card's page.</summary>
internal static class CardLabels
{
    internal static string LastRead(TimeProvider clock, DateTimeOffset at) => "Last read " + PhoneTime.Of(clock).Past(at);

    internal const string Checking = "Checking where a reply goes…";

    internal const string ToTerminal = "Goes to the agent's terminal, as one line.";

    internal const string Busy = "Another reply is on its way to the agent.";

    internal const string AsksNow = "The agent asks a question now. Answer it in Needs You.";

    internal const string Uncertain = "Sindri can't tell whether the last reply reached the agent. Look at the agent's terminal before you send another one.";

    internal const string NoAnswer = "The computer didn't answer, so your reply may have arrived. Your text is still here. Sending the same text again never delivers it twice.";

    internal const string Delivered = "Your reply arrived.";

    internal const string Sent = "Your reply was sent. Look at the agent's terminal to see that it arrived.";

    internal const string Released = "Released. Sindri has no proof that your last reply arrived. If the agent didn't get it, send it again.";

    internal const string Unlisted = "Sindri no longer lists your last reply, so it was released here or on the computer. Sindri has no proof that it arrived. Look at the agent's terminal before you send it again.";

    internal const string ReleaseNoAnswer = "The computer didn't answer, so this phone can't tell whether the reply was released.";

    internal const string TakenId = "Nothing was sent, because another text already waits under this reply. Tap Send again to send yours as a new one.";

    internal const string Held = "Your reply waits for the agent.";

    internal const string TakenBack = "Taken back. Tap Send again.";

    internal const string Unknown = "Sindri answered something this app doesn't know, so your text is still here. Look at the agent's terminal before you send it again.";

    internal const string Copy = "Copy";

    internal const string Copied = "Copied";

    internal const string LinkFailed = "This phone couldn't open the page.";
    internal const string CopyLink = "Copy link";
    internal const string OnlyOnComputer = "This only opens on the computer, not on this phone.";

    // why: the note stays over other cards and boards, so it names its own. The name is short: at the largest text a whole title would take the screen
    internal static string NotMoved(string title, string why)
    {
        const int Longest = 24;
        var seen = new StringInfo(title);
        var name = seen.LengthInTextElements <= Longest ? title : seen.SubstringByTextElements(0, Longest - 1).TrimEnd() + "\u2026";
        return $"\u201c{name}\u201d: {why}";
    }

    internal const string StillMoving = "A card is still moving. Tap again in a moment.";

    internal const string Moving = "Moving…";

    internal const string Gone = "This card left the column. Pick another from the list.";

    // why: without brackets, as the columns beside it; the desktop keeps its own words
    internal static string LeftBehindPill(int count) => string.Create(CultureInfo.InvariantCulture, $"PRs left behind {count}");

    internal const string NotLeftBehind = "This PR isn't left behind anymore. Pick another from the list.";

    internal const string BackToLeftBehind = "Back to PRs left behind";

    internal const string AnotherAgent = ReplyAim.AnotherAgent;

    internal const string TapAgain = "Not sent yet. Another agent works on this card now. Tap Send again to send your text to it.";

    internal const string TookBack = "Taken back. It was not sent.";

    internal const string OnItsWay = "Not taken back, because it is already on its way to the agent.";

    internal const string TakeBackNoAnswer = "The computer didn't answer, so this phone doesn't know yet whether it was taken back.";

    internal const string StillWaits = "Not taken back. It still waits.";

    internal const string CanWait = "No agent is running. Your message waits until the agent takes it.";

    internal const string TapAgainUnseen = "You wrote this before the card showed its agent. Press Send again to send it to this agent.";

    internal const string NotKnown = "Sindri doesn't say whether this message arrived. Look at the terminal before you send it again.";

    internal const string FromComputer = "From the computer";

    /// <summary>Why a waiting reply wasn't taken back.</summary>
    /// <param name="why">What Sindri says.</param>
    /// <returns>A sentence.</returns>
    internal static string NotTakenBack(string why) => $"Not taken back. {why}";

    /// <summary>Where a reply goes, or why none can be sent.</summary>
    /// <param name="state">What Sindri says, or null before the first read.</param>
    /// <param name="typed">Whether the box shows.</param>
    /// <param name="another">Whether the text was typed for the agent before this one.</param>
    /// <returns>A sentence.</returns>
    internal static string Status(CardReplyStateView? state, bool typed, bool another) => state switch
    {
        null => Checking,
        { Availability: "ready", Route: "question" } => typed ? AsksNow : string.Empty,
        { Availability: "ready" } => another ? AnotherAgent : ToTerminal,
        { Availability: "busy" } => Busy,
        { Availability: "uncertain" } => Uncertain,
        { CanWait: true } => CanWait,
        _ => BoardText.Clean(state.Reason ?? "This card has no agent to reply to."),
    };

    /// <summary>The sentence of a waiting reply.</summary>
    /// <param name="note">Sindri's words, cleaned.</param>
    /// <returns>Them, or our own when it sent none.</returns>
    internal static string Waits(string note) => note.Length == 0 ? Held : note;

    /// <summary>The line about how long a reply waits.</summary>
    /// <param name="when">The moment it was sent.</param>
    /// <returns>The line.</returns>
    internal static string WaitingSince(string when) => "Waiting since " + when;

    /// <summary>Whether a refusal says that Sindri never takes this reply id again.</summary>
    /// <param name="code">Sindri's code.</param>
    /// <param name="why">Sindri's words.</param>
    /// <returns>True when it does.</returns>
    // why: an older Sindri answers a released waiting reply with "invalid input" (SND-CLI-003), and only its words tell
    internal static bool IsRuled(string code, string why) =>
        string.Equals(code, "SND-BOARD-013", StringComparison.Ordinal) || why.Contains("with a new id", StringComparison.Ordinal);

    /// <summary>Why a reply wasn't released.</summary>
    /// <param name="why">Sindri's words.</param>
    /// <returns>A sentence.</returns>
    internal static string NotReleased(string why) => why.Split(':')[0] switch
    {
        // why: Sindri also answers this for a send it won't let this phone release, so nothing is claimed about the reply's fate
        _ when why == "reply_not_active: no send with that id" => "This reply was not released.",
        "drain_unverified" => "Not released, because Sindri can't tell yet whether the agent's terminal is done with your reply. Try again in a moment.",
        "reply_not_active" => "Nothing to release: Sindri already knows what became of this reply.",
        _ => why,
    };

    /// <summary>Why a reply wasn't sent. Sindri says some reasons only as a code.</summary>
    /// <param name="code">Sindri's code.</param>
    /// <param name="why">Sindri's words.</param>
    /// <returns>A sentence.</returns>
    internal static string NotSent(string code, string why) => why.Split(':')[0] switch
    {
        "stale_target" => "Nothing was sent, because another agent or question took over on this card. Check your text and send it again.",
        "stale_card" => "Nothing was sent, because the card changed in the meantime. Send it again.",
        "target_busy" => "Nothing was sent, because another reply is on its way to the agent. Send yours after it.",
        "queue_first" => "Nothing was sent, because an earlier message still waits for this agent. Send yours after it.",
        "reply_conflict" => "Nothing was sent, because Sindri knows this reply with another text. Look at the agent's terminal before you send it again.",
        _ when IsRuled(code, why) => "Sindri refused or released this reply before. Send it again.",
        _ => why,
    };

    internal static string Moved(string column) => $"Moved to {column}. Pick another from the list.";

    internal static string NotRead(string why) => $"The replies couldn't be read: {why}";
}
