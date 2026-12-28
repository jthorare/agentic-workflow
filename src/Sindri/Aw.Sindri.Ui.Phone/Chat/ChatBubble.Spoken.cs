using System.Globalization;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <content>What VoiceOver says where the screen tells by place, colour or nearness.</content>
internal sealed partial class ChatBubble
{
    // why: enough to tell two messages apart, and short to listen to
    private const int Named = 40;

    /// <summary>Gets the caption aloud: the side and the colour say that a message is yours, so here the words do.</summary>
    public string CaptionSpoken => IsYours ? "You, " + Caption : Caption;

    /// <summary>Gets what VoiceOver calls its "Show all".</summary>
    public string ShowAllName => "Show all, " + Opening;

    /// <summary>Gets what VoiceOver calls its "Try again".</summary>
    public string RetryName => "Try again, " + Opening;

    /// <summary>Gets what VoiceOver calls its "Dismiss".</summary>
    public string DismissName => "Dismiss, " + Opening;

    // by whole characters as a person sees them, so that no emoji is cut in half
    private string Opening
    {
        get
        {
            var line = Text.AsSpan().Trim();
            var end = line.IndexOf('\n');
            var first = new StringInfo((end < 0 ? line : line[..end]).ToString());
            return first.LengthInTextElements <= Named ? first.String : first.SubstringByTextElements(0, Named);
        }
    }
}
