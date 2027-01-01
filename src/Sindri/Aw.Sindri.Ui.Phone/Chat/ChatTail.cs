using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>
/// The end of the chat's lines, the part that is built (issue 6039): a long chat opens as quickly as a short one. Older lines come in front when the view asks. While a
/// person follows the end, new lines push the oldest out again; further up nothing leaves, so the line being read stays.
/// </summary>
internal sealed class ChatTail : ObservableCollection<object>
{
    private readonly ObservableCollection<object> _lines;
    private readonly Func<bool> _follows;
    private int _size;

    /// <summary>The newest lines of a chat.</summary>
    /// <param name="lines">All lines.</param>
    /// <param name="follows">Whether a person is at the end now.</param>
    /// <param name="size">How many lines are built at first.</param>
    internal ChatTail(ObservableCollection<object> lines, Func<bool> follows, int size)
        : base(lines.TakeLast(size))
    {
        (_lines, _follows, _size, Hidden) = (lines, follows, size, Math.Max(0, lines.Count - size));
        _lines.CollectionChanged += OnLines;
    }

    /// <summary>Gets how many lines before the first one here are not built.</summary>
    internal int Hidden { get; private set; }

    /// <summary>Builds older lines, the newest of them first.</summary>
    /// <param name="count">How many at most.</param>
    internal void Older(int count)
    {
        for (var more = Math.Min(count, Hidden); more > 0; more--)
        {
            Insert(0, _lines[--Hidden]);
        }

        _size = Math.Max(_size, Count);
    }

    /// <summary>Stops listening, because the chat outlives the view.</summary>
    internal void Detach() => _lines.CollectionChanged -= OnLines;

    private void OnLines(object? sender, NotifyCollectionChangedEventArgs e)
    {
        var (from, to) = (e.OldStartingIndex, e.NewStartingIndex);
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            // the chat only ever empties its lines here
            Hidden = 0;
            Clear();
        }
        else if (e.Action == NotifyCollectionChangedAction.Move && from >= Hidden && to >= Hidden)
        {
            // why: the row stays the same, only its place changes
            Move(from - Hidden, to - Hidden);
        }
        else
        {
            // the chat's lines only come one at a time, go one at a time, or move
            if (e.OldItems is not null)
            {
                Went(from);
            }

            if (e.NewItems is [{ } line, ..])
            {
                Came(to, line);
            }
        }

        Cut();
    }

    // why: a page put in above the first line stays unbuilt until the view asks for it
    private void Came(int at, object line)
    {
        if (Count > 0 && at <= Hidden)
        {
            Hidden++;
        }
        else
        {
            Insert(at - Hidden, line);
        }
    }

    private void Went(int at)
    {
        if (at < Hidden)
        {
            Hidden--;
        }
        else
        {
            RemoveAt(at - Hidden);
        }
    }

    private void Cut()
    {
        if (!_follows())
        {
            _size = Math.Max(_size, Count);
        }

        while (Count > _size)
        {
            RemoveAt(0);
            Hidden++;
        }
    }
}
