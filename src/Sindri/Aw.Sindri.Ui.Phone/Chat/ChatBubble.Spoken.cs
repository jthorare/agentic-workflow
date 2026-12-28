using System.Globalization;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <content>What VoiceOver says where the screen tells by place, colour or nearness.</content>
internal sealed partial class ChatBubble
{
    // why: enough to tell two messages apart, and short to listen to
    private const int Named = 40;

    // more characters than that start needs
    private const int Walked = 400;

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
    // why: every line that comes or goes numbers all messages again, and a text never changes
    internal string Opening => field ??= StartOf(Text);

    private string Apart => Number > 0 ? string.Create(CultureInfo.InvariantCulture, $"{Opening}, {Number}") : Opening;

    private static string StartOf(string text)
    {
        var line = text.AsSpan().Trim();
        var end = line.IndexOf('\n');
        line = end < 0 ? line : line[..end];

        // why: StringInfo walks all it is given, and a line can have 20,000 characters
        if (line.Length > Walked)
        {
            line = line[..(char.IsHighSurrogate(line[Walked - 1]) ? Walked - 1 : Walked)];
        }

        var first = new StringInfo(line.ToString());
        return first.LengthInTextElements <= Named ? first.String : first.SubstringByTextElements(0, Named);
    }
}
