using System.Globalization;
using Aw.Sindri.Ui.Phone.Chat;

namespace Aw.Sindri.Ui.Phone.SessionPage;

/// <summary>What the page of one session says.</summary>
internal static class SessionWords
{
    internal const string Comes = "The chat comes when the agent has started";
    internal const string NoChat = "This session has no chat. Use its terminal.";
    internal const string NotOpen = "Sindri on the computer doesn't give this phone the chat yet. Use the terminal.";
    internal const string Lost = "May have arrived";
    internal const string LookThere = "May have arrived. Look in the terminal.";
    internal const string Working = "Working…";
    internal const string Away = "Away";
    internal const string Loading = "Loading the chat…";
    internal const string HasEnded = "This session has ended";
    internal const string ReadOnly = "Read only here. Type in its terminal.";

    /// <summary>Gets the session's agent as the other side of a chat.</summary>
    internal static ChatSubject Subject { get; } = new(
        Box: "Message the agent",
        Asks: "The agent is asking. Answer in the terminal.",
        Working: null,
        Waiting: Comes,
        NoChat: NoChat,
        TapAgain: "This session has a new conversation. Tap Send again to send this to it.",
        Lost: Lost,
        LookThere: LookThere,
        PlaceRefused: "SND-CHAT-006")
    {
        RetriesUncertain = true,
        IdTooOld = "SND-CHAT-004",
    };

    internal static string Agent(string provider) => string.Equals(provider, "codex", StringComparison.Ordinal) ? "Codex" : "Claude Code";

    internal static string AwaySince(string time) => $"{Away}. Last read {time}";

    internal static string Failed(int count) => Count(count, "message wasn't sent", "messages weren't sent");

    internal static string Unsure(int count) => Count(count, "message may have arrived", "messages may have arrived");

    internal static string Waits(int count) => Count(count, "message waits", "messages wait");

    private static string Count(int count, string one, string many) => string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? one : many)}");
}
