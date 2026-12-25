using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Linear;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>
/// An issue's comments as threads (boards spec D5): each first comment with its replies under it and a reply box of its own. The threads are built from the
/// comments' parent ids (<see cref="LinearThreads"/>); a reply is posted with its thread's first comment as the parent, through the comment route. Every text is
/// Linear's and is drawn plain: control characters and bidirectional marks are dropped, only http(s) links open, and a picture is a placeholder that is never fetched.
/// </summary>
/// <param name="api">The API.</param>
/// <param name="clock">The clock, for "30m ago".</param>
internal sealed class ThreadedCommentPanelViewModel(ISindriApi api, TimeProvider clock) : ObservableObject
{
    private readonly Dictionary<string, CommentThreadViewModel> _byRoot = new(StringComparer.Ordinal);
    private IReadOnlyList<LinearComment> _comments = [];
    private Func<Uri, CancellationToken, Task<bool>> _open = static (_, _) => Task.FromResult(false);

    /// <summary>A reply landed in Linear: the comment as posted, with its thread's first comment as its parent.</summary>
    internal event EventHandler<ValueEventArgs<LinearComment>>? Posted;

    /// <summary>A reply box's text or lock changed: what would be lost by leaving may have.</summary>
    internal event EventHandler? DraftsChanged;

    /// <summary>A thread asked for focus on its reply box or its Reply button: the view moves it.</summary>
    internal event EventHandler<CommentThreadFocusEventArgs>? FocusRequested;

    /// <summary>The threads, newest first: one list for the panel's life, so a re-read builds only the cards that are new and a box being typed in keeps its focus.</summary>
    public ObservableCollection<CommentThreadViewModel> Threads { get; } = [];

    /// <summary>True when there are comments.</summary>
    public bool HasThreads => Threads.Count > 0;

    /// <summary>The heading over the threads: "Comments (3)", replies counted.</summary>
    public string Heading { get; private set => Set(ref field, value); } = Labels.LinearIssueComments(0);

    /// <summary>True when the owner may reply: the issue takes writes.</summary>
    public bool CanReply
    {
        get;
        internal set
        {
            Set(ref field, value);
            foreach (var thread in _byRoot.Values)
            {
                thread.Allowed = value;
            }
        }
    }

    /// <summary>True when a typed reply is not posted.</summary>
    internal bool HasDraft => _byRoot.Values.Any(static t => t.HasDraft);

    /// <summary>True when a typed reply was never sent, or was refused: it is not in Linear.</summary>
    internal bool HasUnposted => _byRoot.Values.Any(static t => t.HasDraft && !t.IsUnknown);

    /// <summary>True when a reply had no answer: it may be in Linear.</summary>
    internal bool HasUnknown => _byRoot.Values.Any(static t => t.IsUnknown);

    /// <summary>True while a reply is out.</summary>
    internal bool IsPosting => _byRoot.Values.Any(static t => t.IsPosting);

    /// <summary>True while a reply is out or its outcome is unknown.</summary>
    internal bool IsLocked => _byRoot.Values.Any(static t => t.IsLocked);

    /// <summary>The thread that last had keyboard focus, named by the view: a re-read moves the other threads around it, because a moved card is built again and loses focus.</summary>
    internal CommentThreadViewModel? Focused { get; set; }

    /// <summary>Where a reply goes: the API and the issue; null before the first load.</summary>
    internal (Uri Url, string Key)? Target { get; private set; }

    /// <summary>The issue's team key, for a refusal's words.</summary>
    internal string Team { get; private set; } = string.Empty;

    /// <summary>Shows an issue's comments. The same issue again keeps every open reply box; another issue drops them.</summary>
    /// <param name="url">The base URL.</param>
    /// <param name="key">The issue key.</param>
    /// <param name="team">The issue's team key.</param>
    /// <param name="comments">The comments, in any order.</param>
    /// <param name="open">What a link in a comment calls to open its address.</param>
    internal void Load(Uri url, string key, string team, IReadOnlyList<LinearComment> comments, Func<Uri, CancellationToken, Task<bool>> open)
    {
        if (Target is var (_, shown) && !string.Equals(shown, key, StringComparison.Ordinal))
        {
            Clear();
        }

        (Target, Team, _comments, _open) = ((url, key), team, comments, open);
        Draw();
    }

    /// <summary>Re-words every comment's age from the clock now.</summary>
    internal void Age()
    {
        var now = clock.GetUtcNow();
        foreach (var thread in Threads)
        {
            thread.Head?.Age(now);
            foreach (var reply in thread.Replies)
            {
                reply.Age(now);
            }
        }
    }

    /// <summary>Drops every typed reply and closes the boxes; the comments stay.</summary>
    internal void Discard()
    {
        foreach (var thread in _byRoot.Values)
        {
            thread.Reset();
        }
    }

    /// <summary>Drops the comments and every reply box: the panel is empty until the next load. An answer still on its way is ignored.</summary>
    internal void Clear()
    {
        foreach (var thread in _byRoot.Values)
        {
            thread.Drop();
        }

        _byRoot.Clear();
        (Target, Team, _comments, Focused) = (null, string.Empty, [], null);
        Threads.Clear();
        OnChanged(nameof(HasThreads));
        Heading = Labels.LinearIssueComments(0);
    }

    /// <summary>A thread's reply landed: it joins the thread at once, and <see cref="Posted"/> tells the owner of the issue's comments.</summary>
    /// <param name="thread">The thread replied in.</param>
    /// <param name="comment">The comment as the answer carried it.</param>
    internal void Replied(CommentThreadViewModel thread, LinearComment comment)
    {
        var reply = comment with { ParentId = thread.RootId };
        _comments = [reply, .. _comments.Where(c => !string.Equals(c.Id, reply.Id, StringComparison.Ordinal))];
        Draw();
        Posted?.Invoke(this, new ValueEventArgs<LinearComment>(reply));
    }

    /// <summary>A reply box changed.</summary>
    internal void DraftChanged() => DraftsChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>A thread asks for focus.</summary>
    /// <param name="thread">The thread.</param>
    /// <param name="where">Its reply box or its Reply button.</param>
    internal void Focus(CommentThreadViewModel thread, CommentThreadFocus where) => FocusRequested?.Invoke(this, new CommentThreadFocusEventArgs(thread, where));

    private void Draw()
    {
        var now = clock.GetUtcNow();
        var built = LinearThreads.Build(_comments);
        var threads = new List<CommentThreadViewModel>(built.Count);
        foreach (var thread in built)
        {
            if (!_byRoot.TryGetValue(thread.RootId, out var shown))
            {
                shown = new CommentThreadViewModel(this, api, thread.RootId) { Allowed = CanReply };
                _byRoot[thread.RootId] = shown;
            }

            shown.Show(thread.Head is { } head ? Comment(head, now) : null, [.. thread.Replies.Select(r => Comment(r, now))]);
            threads.Add(shown);
        }

        // A thread Linear no longer serves goes, unless a reply is typed in it: that text is not thrown away by a re-read.
        foreach (var gone in _byRoot.Values.Where(t => !threads.Contains(t)).ToList())
        {
            if (gone.HasDraft || gone.IsLocked)
            {
                threads.Add(gone);
            }
            else
            {
                gone.Drop();
                _ = _byRoot.Remove(gone.RootId);
            }
        }

        Patch.To(Threads, threads, stays: Focused);
        OnChanged(nameof(HasThreads));
        Heading = Labels.LinearIssueComments(_comments.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count());
    }

    private LinearCommentViewModel Comment(LinearComment comment, DateTimeOffset now) =>
        new(UntrustedText.Line(comment.Author.Name), comment.CreatedAt, now, LinearText.Lines(comment.Body, _open), comment.Sindri);
}
