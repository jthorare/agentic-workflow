using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <content>Tells what the other side said since the chat began to read.</content>
internal sealed partial class ChatTalk
{
    private readonly List<string> _news = [];

    // false until a read came whole since the reads began: what that one brings was said before
    private bool _caughtUp;

    /// <summary>Raised after a read that brought new messages of the other side; <see cref="News"/> holds them while it is raised.</summary>
    internal event EventHandler? Heard;

    /// <summary>Gets the new messages of the other side, oldest first.</summary>
    internal IReadOnlyList<string> News => _news;

    private void Hear(IReadOnlyList<MateMessageView> messages, long? after)
    {
        foreach (var message in messages)
        {
            if ((after is not { } last || message.Seq > last) && !Is(message.From, "you"))
            {
                _news.Add(UntrustedText.Block(message.Text));
            }
        }
    }

    private void TellNews()
    {
        if (_caughtUp && _news.Count > 0)
        {
            Heard?.Invoke(this, EventArgs.Empty);
        }

        _news.Clear();
        _caughtUp = true;
    }

    private void ForgetNews()
    {
        _news.Clear();
        _caughtUp = false;
    }
}
