using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>
/// The lines of the chat in order: what the transcript holds, then your messages that it doesn't hold yet. When one of them turns up in the transcript, its bubble moves
/// to that place, so nothing shows twice.
/// </summary>
/// <param name="clock">Knows the phone's time zone.</param>
/// <param name="subject">What is special about the other side.</param>
internal sealed class ChatLines(TimeProvider clock, ChatSubject subject)
{
    // why: the view builds only the end, and reading back this far builds them all; the computer has the rest
    private const int Most = 500;

    // one that takes longer may never come
    private static readonly TimeSpan _soon = TimeSpan.FromMinutes(1);

    // oldest first; they stand at the end of the lines
    private readonly List<ChatBubble> _open = [];

    // the messages among all lines, your open ones too
    private int _bubbles;

    /// <summary>Gets the messages (<see cref="ChatBubble"/>) and dividers (<see cref="ChatDivider"/>).</summary>
    internal ObservableCollection<object> All
    {
        get
        {
            if (field is null)
            {
                field = [];
                field.CollectionChanged += static (lines, _) => NumberAlike((IEnumerable<object>)lines!);
            }

            return field;
        }
    }

    /// <summary>Gets your messages that the transcript does not hold, oldest first.</summary>
    internal IReadOnlyList<ChatBubble> Open => _open;

    /// <summary>Gets a value indicating whether no message of the transcript is here yet.</summary>
    internal bool IsBare => All.Count == _open.Count;

    /// <summary>Gets a value indicating whether it holds as many messages as it keeps.</summary>
    internal bool IsFull => Held >= Most;

    /// <summary>Gets a value indicating whether the oldest messages were let go.</summary>
    internal bool LetGo { get; private set; }

    /// <summary>Gets how many times a message was looked at to count the messages.</summary>
    internal int LinesCounted { get; private set; }

    private int Held => _bubbles - _open.Count;

    /// <summary>Gets a value indicating whether a message of yours should turn up in the transcript any moment.</summary>
    internal bool Expects => _open.Exists(b => clock.GetUtcNow() - b.LastTried < _soon);

    /// <summary>Whether a message of yours is not in the transcript yet.</summary>
    /// <param name="bubble">Its bubble.</param>
    /// <returns>True while it isn't.</returns>
    internal bool IsOpen(ChatBubble bubble) => _open.Contains(bubble);

    // two messages that start alike would have buttons of one name
    private static void NumberAlike(IEnumerable<object> lines)
    {
        foreach (var alike in lines.OfType<ChatBubble>().GroupBy(static b => b.Opening, StringComparer.Ordinal))
        {
            var several = alike.Skip(1).Any();
            var number = 0;
            foreach (var bubble in alike)
            {
                bubble.Number = several ? ++number : 0;
            }
        }
    }

    /// <summary>Adds a message of yours that is on its way.</summary>
    /// <param name="bubble">Its bubble.</param>
    internal void Hold(ChatBubble bubble)
    {
        All.Add(bubble);
        Count(bubble, 1);
        _open.Add(bubble);
    }

    /// <summary>Takes back a message of yours that never left.</summary>
    /// <param name="bubble">Its bubble.</param>
    internal void Drop(ChatBubble bubble)
    {
        _ = _open.Remove(bubble);
        Remove(bubble);
    }

    /// <summary>Adds the messages of the transcript that come after a place.</summary>
    /// <param name="messages">The messages, oldest first.</param>
    /// <param name="after">The place of the last one it has, or null.</param>
    /// <returns>The place of the last one now.</returns>
    internal long? Take(IReadOnlyList<MateMessageView> messages, long? after)
    {
        foreach (var message in messages)
        {
            if (after is not { } last || message.Seq > last)
            {
                Add(message);
                after = message.Seq;
            }
        }

        return after;
    }

    // why: with the same words twice, the line goes to the delivered one first: the other may be lost and must keep its retry
    private void Add(MateMessageView message)
    {
        if (string.Equals(message.From, "you", StringComparison.Ordinal) && (_open.Find(b => b.IsDelivered && b.Is(message)) ?? _open.Find(b => b.Is(message))) is { } mine)
        {
            var (from, to) = (All.IndexOf(mine), All.IndexOf(_open[0]));
            if (from != to)
            {
                All.Move(from, to);
            }

            _ = _open.Remove(mine);
            mine.Arrived(message.At);
            Trim();
            return;
        }

        Insert(new ChatBubble(message, clock));
    }

    /// <summary>Adds older messages above all lines, as many as still fit. One of your open ones can be among them; its bubble moves there.</summary>
    /// <param name="messages">The messages, oldest first.</param>
    /// <returns>How many fitted.</returns>
    internal int Prepend(IReadOnlyList<MateMessageView> messages)
    {
        var fit = Math.Min(messages.Count, Most - Held);
        LetGo |= fit < messages.Count;
        // why: each goes in at the top, the newest of them first, so no one takes it for a new message
        for (var i = 1; i <= fit; i++)
        {
            var line = Older(messages[^i]);
            All.Insert(0, line);
            Count(line, 1);
        }

        return fit;
    }

    private ChatBubble Older(MateMessageView message)
    {
        if (!string.Equals(message.From, "you", StringComparison.Ordinal) || (_open.FindLast(b => b.IsDelivered && b.Is(message)) ?? _open.FindLast(b => b.Is(message))) is not { } mine)
        {
            return new ChatBubble(message, clock);
        }

        _ = _open.Remove(mine);
        Remove(mine);
        mine.Arrived(message.At);
        return mine;
    }

    /// <summary>Adds a divider after what the transcript holds, unless the same one is the last thing there.</summary>
    /// <param name="words">Its words.</param>
    internal void Divide(string words)
    {
        var at = All.Count - _open.Count;
        if (at == 0 || All[at - 1] is not ChatDivider last || !string.Equals(last.Text, words, StringComparison.Ordinal))
        {
            Insert(new ChatDivider(words));
        }
    }

    /// <summary>
    /// The other side started a new conversation. Nobody will see there whether an open message reached the old one. A refused one was never typed, so it stays
    /// open below the divider, with its retry.
    /// </summary>
    internal void Leave()
    {
        foreach (var bubble in _open.ToArray())
        {
            if (bubble.Id is null)
            {
                // why: the open ones stand at the end of the lines
                All.Move(All.IndexOf(bubble), All.Count - 1);
                continue;
            }

            bubble.Say(subject.Lost, doubtful: true);
            _ = _open.Remove(bubble);
        }

        if (All.Count > _open.Count)
        {
            Divide(ChatWords.NewConversation);
        }
    }

    private void Insert(object line)
    {
        All.Insert(All.Count - _open.Count, line);
        Count(line, 1);
        Trim();
    }

    private void Remove(ChatBubble bubble)
    {
        if (All.Remove(bubble))
        {
            Count(bubble, -1);
        }
    }

    private void Count(object line, int by)
    {
        if (line is ChatBubble)
        {
            _bubbles += by;
            LinesCounted++;
        }
    }

    // Lets the oldest messages go.
    private void Trim()
    {
        for (var over = Held - Most; over > 0; All.RemoveAt(0))
        {
            over -= All[0] is ChatBubble ? 1 : 0;
            Count(All[0], -1);
            LetGo = true;
        }
    }
}
