using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>
/// The lines of the chat in order: what the transcript holds, then your messages that it doesn't hold yet. When one of them turns up in the transcript, its bubble moves
/// to that place, so nothing shows twice.
/// </summary>
/// <param name="clock">Knows the phone's time zone.</param>
internal sealed class MateLines(TimeProvider clock)
{
    private const int Most = 500;

    // oldest first; they stand at the end of the lines
    private readonly List<MateBubble> _open = [];

    /// <summary>Gets the messages (<see cref="MateBubble"/>) and dividers (<see cref="MateDivider"/>).</summary>
    internal ObservableCollection<object> All { get; } = [];

    /// <summary>Gets a value indicating whether a message of yours is not in the transcript yet.</summary>
    internal bool HasOpen => _open.Count > 0;

    /// <summary>Whether a message of yours is not in the transcript yet.</summary>
    /// <param name="bubble">Its bubble.</param>
    /// <returns>True while it isn't.</returns>
    internal bool IsOpen(MateBubble bubble) => _open.Contains(bubble);

    /// <summary>Adds a message of yours that is on its way.</summary>
    /// <param name="bubble">Its bubble.</param>
    internal void Hold(MateBubble bubble)
    {
        All.Add(bubble);
        _open.Add(bubble);
    }

    /// <summary>Takes back a message of yours that never left.</summary>
    /// <param name="bubble">Its bubble.</param>
    internal void Drop(MateBubble bubble)
    {
        _ = _open.Remove(bubble);
        _ = All.Remove(bubble);
    }

    /// <summary>Adds a message of the transcript.</summary>
    /// <param name="message">The message.</param>
    internal void Add(MateMessageView message)
    {
        if (string.Equals(message.From, "you", StringComparison.Ordinal) && _open.Find(b => b.Is(message)) is { } mine)
        {
            var (from, to) = (All.IndexOf(mine), All.IndexOf(_open[0]));
            if (from != to)
            {
                All.Move(from, to);
            }

            _ = _open.Remove(mine);
            mine.Arrived(message.At);
            return;
        }

        Insert(new MateBubble(message, clock));
    }

    /// <summary>Adds a divider after what the transcript holds.</summary>
    /// <param name="words">Its words.</param>
    internal void Divide(string words) => Insert(new MateDivider(words));

    /// <summary>The Mate started a new conversation. Nobody will see there whether an open message reached the old one.</summary>
    internal void Leave()
    {
        foreach (var bubble in _open)
        {
            bubble.Say(MateChatWords.Lost);
        }

        _open.Clear();
        if (All.Count > 0)
        {
            Divide(MateChatWords.NewConversation);
        }
    }

    private void Insert(object line)
    {
        All.Insert(All.Count - _open.Count, line);
        if (All.Count > Most + _open.Count)
        {
            All.RemoveAt(0);
        }
    }
}
