using System.Globalization;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <content>What VoiceOver says where the screen tells by place, colour or nearness.</content>
internal sealed partial class ChatBubble
{
    // why: enough to tell two messages apart, and short to listen to
    private const int Named = 40;

    /// <summary>Gets what VoiceOver calls its "Show all".</summary>
    public string ShowAllName => "Show all, " + Apart;

    /// <summary>Gets what VoiceOver calls its "Try again".</summary>
    public string RetryName => "Try again, " + Apart;

    /// <summary>Gets what VoiceOver calls its "Dismiss".</summary>
    public string DismissName => "Dismiss, " + Apart;

    /// <summary>Gets or sets which of several messages with the same start it is, counted from one; zero for the only one.</summary>
    internal int Number
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                OnChanged(nameof(ShowAllName));
                OnChanged(nameof(RetryName));
                OnChanged(nameof(DismissName));
            }
        }
    }

    /// <summary>Gets the start of the message, as its buttons say it.</summary>
    internal string Opening
    {
        get
        {
            var line = Text.AsSpan().Trim();
            var end = line.IndexOf('\n');
            var first = new StringInfo((end < 0 ? line : line[..end]).ToString());
            return first.LengthInTextElements <= Named ? first.String : first.SubstringByTextElements(0, Named);
        }
    }

    private string Apart => Number > 0 ? string.Create(CultureInfo.InvariantCulture, $"{Opening}, {Number}") : Opening;
}
