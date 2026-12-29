using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <content>Tells what the other side said since the chat began to read.</content>
internal sealed partial class ChatTalk
{
    // why: iOS queues what is announced, so a side that writes a lot would talk without end
    private static readonly TimeSpan _quiet = TimeSpan.FromSeconds(10);

    private readonly List<string> _news = [];
    private DateTimeOffset _toldAt = DateTimeOffset.MinValue;

    // false until a read came whole since the reads began: what that one brings was said before
    private bool _caughtUp;

    /// <summary>Raised after a read that brought new messages of the other side; <see cref="News"/> holds them while it is raised.</summary>
    internal event EventHandler? Heard;

    /// <summary>Gets the new messages of the other side, oldest first.</summary>
    internal IReadOnlyList<string> News => _news;

    /// <summary>
    /// Sets a value indicating whether what comes while nothing is read still counts as new: true while the page is looked at and the link is being made again.
    /// </summary>
    internal bool KeepsNews { private get; set; }

    private void Hear(IReadOnlyList<MateMessageView> messages, long? after)
    {
        foreach (var message in messages)
        {
            if ((after is not { } last || message.Seq > last) && !Is(message.From, "you") && UntrustedText.Block(message.Text) is var text && !string.IsNullOrWhiteSpace(text))
            {
                _news.Add(text);
            }
        }
    }

    private void TellNews()
    {
        if (_caughtUp && _news.Count > 0)
        {
            var now = _clock.GetUtcNow();
            if (now - _toldAt < _quiet)
            {
                return;   // why: a later read says them, also one that brings nothing
            }

            _toldAt = now;
            Heard?.Invoke(this, EventArgs.Empty);
        }

        _news.Clear();
        // why: before there is a chat, nothing was seen that a message could be newer than
        _caughtUp = _caughtUp || HasChat;
    }

    /// <summary>What the next read brings counts as seen before, as on opening.</summary>
    internal void ForgetNews()
    {
        _news.Clear();
        _caughtUp = false;
    }
}
