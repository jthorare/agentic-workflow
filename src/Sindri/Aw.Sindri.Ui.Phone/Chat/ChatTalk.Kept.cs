namespace Aw.Sindri.Ui.Phone.Chat;

/// <content>What of the chat is kept, also after the app ends, and what a page reads off it.</content>
internal sealed partial class ChatTalk
{
    // how long a delivered message waits for its line, also over restarts
    private static readonly TimeSpan _letGo = TimeSpan.FromDays(1);

    // true from a load of kept messages until the first complete read
    private bool _sheds;

    // why: the reason of a doubted message's last try stands under the box only while that message is in doubt
    private (ChatBubble Bubble, string Words)? _refusedTry;

    /// <summary>Gets or sets a value indicating whether the other side takes messages at all. The messages keep their strength when it doesn't.</summary>
    internal bool CanType
    {
        get;
        set
        {
            if (field != value)
            {
                Tell(ref field, value);
                foreach (var bubble in _lines.Open)
                {
                    bubble.Shut(!value);
                }
            }
        }
    } = true;

    /// <summary>Raised when a read, a send or typing changed what the chat holds.</summary>
    internal event EventHandler? Changed;

    /// <summary>Gets how many of your messages are sent and wait for the other side to take them.</summary>
    internal int Queued => _lines.Open.Count(static b => !b.IsUnsettled);

    /// <summary>Gets how many of your messages may or may not be there.</summary>
    internal int Unsure => _lines.Open.Count(static b => b.IsDoubtful);

    /// <summary>Gets how many of your messages were not sent and wait for a tap.</summary>
    internal int Failed => _lines.Open.Count(static b => b.IsRefused || (b.CanRetry && !b.IsDoubtful));

    /// <summary>Takes back what was kept, and keeps from here on. Nothing is sent by this.</summary>
    /// <param name="memory">Where this chat keeps it.</param>
    internal void Remember(IChatMemory memory)
    {
        if (memory.Load() is { } kept)
        {
            (_conversation, _typedFor) = (kept.Conversation, kept.TypedFor);
            foreach (var message in kept.Messages)
            {
                _lines.Hold(ChatBubble.Kept(message, _clock, Again, Forget, Subject));
            }

            Draft = kept.Draft;
            _sheds = true;
        }

        _memory = memory;
    }

    // takes a message away that can't be sent again from here; what was typed stays in the transcript if it arrived
    private void Forget(ChatBubble bubble)
    {
        if (bubble.CanDismiss)
        {
            _lines.Drop(bubble);
            DropStaleReason();
            Keep();
        }
    }

    // why: a delivered one whose line lies before what is read, or never comes, would stay for good. Only after the read: let go sooner, its line could settle a
    // lost one with the same words. So one stays while a doubted one has its words: an older page may still bring its line, and it has Dismiss
    private void Shed()
    {
        if (!_sheds)
        {
            return;
        }

        _sheds = false;
        var old = _clock.GetUtcNow() - _letGo;
        var doubted = _lines.Open.Where(static b => b.IsDoubtful).Select(static b => b.Text).ToHashSet(StringComparer.Ordinal);
        foreach (var bubble in _lines.Open.Where(b => b.IsDelivered && b.Tried < old && !doubted.Contains(b.Text)).ToArray())
        {
            _lines.Drop(bubble);
        }
    }

    /// <summary>Stops keeping: the page is gone, and another one of the same chat may write now.</summary>
    internal void LetGo()
    {
        _memory?.Flush();
        _memory = null;
    }

    // Takes the reason of a try away once its message is no longer in doubt: it arrived, was dismissed or stayed in another conversation.
    private void DropStaleReason()
    {
        if (_refusedTry is { } tried && !_lines.IsOpen(tried.Bubble))
        {
            _refusedTry = null;
            Note = Is(Note, tried.Words) ? null : Note;
        }
    }

    // soon is for a key in the box: everything else, a send first of all, is kept before the next step
    private void Keep(bool soon = false)
    {
        var kept = new KeptChat(Draft, _typedFor, _conversation, [.. _lines.Open.Select(static b => b.ToKeep())]);
        if (soon)
        {
            _memory?.SaveSoon(kept);
        }
        else
        {
            _memory?.Save(kept);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
