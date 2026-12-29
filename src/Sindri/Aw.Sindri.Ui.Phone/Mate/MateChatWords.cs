using Aw.Sindri.Ui.Phone.Chat;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>What the chat with the Mate says that another chat wouldn't.</summary>
internal static class MateChatWords
{
    internal const string Lost = "May not have arrived";
    internal const string LookThere = "May not have arrived. Look in the terminal.";
    internal const string TapAgain = "The Mate has a new conversation. Tap Send again to send this to it.";
    internal const string Waiting = "Waiting for the Mate's chat…";
    internal const string NoChat = "Chat isn't available for this Mate. Use its terminal.";

    /// <summary>Gets the Mate as the other side of a chat.</summary>
    internal static ChatSubject Subject { get; } = new(
        Box: "Message Mate",
        Asks: "The Mate is asking you something",
        Working: "Working…",
        Waiting: Waiting,
        NoChat: NoChat,
        TapAgain: TapAgain,
        Lost: Lost,
        LookThere: LookThere,
        PlaceRefused: "SND-MATE-014")
    {
        IdTooOld = "SND-MATE-012",
        Name = "Mate",
    };
}
