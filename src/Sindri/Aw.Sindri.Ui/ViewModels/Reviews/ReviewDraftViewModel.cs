using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One PR's review before GitHub has it (issue 3099): the text, the line comments and how the last send ended. Words leave it only when GitHub has them or the person removes them.</summary>
internal sealed partial class ReviewDraftViewModel : ObservableObject
{
    private readonly List<ReviewDraftCommentViewModel> _comments = [];
    private bool _noDiff;   // the diff could not be read, so no comment has a line

    internal ReviewDraftViewModel(string key, ReviewDraftPrefs? stored = null)
    {
        Key = key;
        Body = stored?.Body ?? string.Empty;
        _tries.AddRange(stored?.Tries ?? []);
        foreach (var comment in stored?.Comments ?? [])
        {
            Keep(new ReviewDraftCommentViewModel(comment));
        }
    }

    /// <summary>The words over the comments that lost their line.</summary>
    public const string AdriftText = Labels.ReviewAdrift;

    /// <summary>True when the stored draft of this PR could not be read: nothing is written over it.</summary>
    internal bool IsUnread { get; set; }

    /// <summary>"owner/name#N"; empty before a PR is shown.</summary>
    internal string Key { get; }

    /// <summary>True once a PR is shown.</summary>
    public bool IsBound => Key.Length > 0;

    /// <summary>The review's text.</summary>
    public string Body
    {
        get;
        set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, value ?? string.Empty);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    } = string.Empty;

    /// <summary>"1 comment not sent yet"; empty for none.</summary>
    public string PendingText => Labels.ReviewPending(_comments.Count(static c => c.IsWritten));

    /// <summary>How the last send ended; empty before one.</summary>
    public string Outcome { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>"Sending…" while a send is on its way; empty otherwise.</summary>
    public string SendingText => IsSending ? Labels.ReviewSending : string.Empty;

    /// <summary>True while a send is on its way.</summary>
    internal bool IsSending
    {
        get;
        set
        {
            field = value;
            OnChanged(nameof(IsIdle));
            OnChanged(nameof(SendingText));
        }
    }

    /// <summary>True when "Run failed checks again" can be pressed.</summary>
    public bool IsRerunIdle { get; internal set => Set(ref field, value); } = true;

    /// <summary>True when the send buttons can be pressed.</summary>
    public bool IsIdle => IsBound && !IsSending;

    /// <summary>The comments whose line the diff no longer has.</summary>
    public IReadOnlyList<ReviewDraftCommentViewModel> Adrift { get; private set => Set(ref field, value); } = [];

    /// <summary>True when a comment lost its line.</summary>
    public bool HasAdrift => Adrift.Count > 0;

    /// <summary>The words or the send's id changed.</summary>
    internal event EventHandler? Changed;

    /// <summary>The comment on <paramref name="line"/> of <paramref name="file"/>, a new empty one when it has none.</summary>
    internal ReviewDraftCommentViewModel On(ReviewDiffFileViewModel file, ReviewDiffLineViewModel line, string head)
    {
        if (line.Comment is { } there)
        {
            return there;
        }

        var around = NewSide(file).FirstOrDefault(l => ReferenceEquals(l.Line, line)).Around;
        var made = new ReviewDraftCommentViewModel(new ReviewDraftCommentPrefs(line.Path, line.NewNumber ?? 0, line.Text, string.Empty, around, head));
        Keep(made);
        made.Put(line);
        return made;
    }

    internal void Remove(ReviewDraftCommentViewModel comment)
    {
        comment.Put(line: null);
        _ = _comments.Remove(comment);
        ShowAdrift([.. Adrift.Where(c => !ReferenceEquals(c, comment))]);
        Touch();
    }

    /// <summary>Puts each comment under its line of the diff as read now; one whose line is gone, or could be several, is adrift.</summary>
    internal void Attach(IEnumerable<ReviewDiffFileViewModel> files, string head)
    {
        _noDiff = false;
        _ = _comments.RemoveAll(static c => !c.IsWritten);

        // why: a file's lines can be costly to make, so only the commented files are asked for theirs
        var lines = files.Where(f => _comments.Exists(c => string.Equals(c.Path, f.Path, StringComparison.Ordinal)))
            .SelectMany(NewSide)
            .ToLookup(static l => l.Line.Path, StringComparer.Ordinal);
        foreach (var comment in _comments)
        {
            Place(comment, lines[comment.Path], head);
        }

        ShowAdrift([.. _comments.Where(static c => c.On is null)]);
        OnChanged(nameof(PendingText));
    }

    /// <summary>The diff could not be read: the comments wait without a line, and none is called lost.</summary>
    internal void Detach()
    {
        _noDiff = true;
        _ = _comments.RemoveAll(static c => !c.IsWritten);
        foreach (var comment in _comments)
        {
            comment.Put(line: null);
        }

        ShowAdrift([]);
        OnChanged(nameof(PendingText));
    }

    /// <summary>What a restart needs; null when there is nothing to keep.</summary>
    internal ReviewDraftPrefs? Stored()
    {
        var comments = _comments.Where(static c => c.IsWritten).Select(static c => c.Stored()).ToList();
        return Body.Length == 0 && comments.Count == 0 && _tries.Count == 0 ? null : new ReviewDraftPrefs(Body, comments, _tries.Count == 0 ? null : [.. _tries]);
    }

    /// <summary>The stored draft was read after all: its words go before the ones typed since.</summary>
    /// <returns>True when words came back.</returns>
    internal bool Recover(ReviewDraftPrefs? stored)
    {
        IsUnread = false;
        _tries.InsertRange(0, stored?.Tries ?? []);
        if (stored is { Body.Length: > 0 })
        {
            Body = Body.Length == 0 ? stored.Body : stored.Body + "\n" + Body;
        }

        TakeBack(stored?.Comments ?? []);
        var words = stored is { Body.Length: > 0 } or { Comments.Count: > 0 };
        if (words)
        {
            Outcome = Labels.ReviewReadBack;
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return words;
    }

    private void TakeBack(IReadOnlyList<ReviewDraftCommentPrefs> stored)
    {
        foreach (var comment in stored)
        {
            if (!_comments.Exists(c => c.Stored() == comment))
            {
                Keep(new ReviewDraftCommentViewModel(comment));
            }
        }
    }

    // Each line of the head's version, with the text of the lines above and below it in its hunk.
    private static IEnumerable<(ReviewDiffLineViewModel Line, string Around)> NewSide(ReviewDiffFileViewModel file)
    {
        foreach (var hunk in file.Hunks)
        {
            var lines = hunk.Lines.Where(static l => l.NewNumber is not null).ToList();
            for (var i = 0; i < lines.Count; i++)
            {
                yield return (lines[i], (i > 0 ? lines[i - 1].Text : string.Empty) + "\n" + (i + 1 < lines.Count ? lines[i + 1].Text : string.Empty));
            }
        }
    }

    // why: many lines have the same text, so the neighbours must agree too (one of them, when no line has both), and after new commits the number proves nothing
    private static void Place(ReviewDraftCommentViewModel comment, IEnumerable<(ReviewDiffLineViewModel Line, string Around)> lines, string head)
    {
        var text = lines.Where(l => l.Line.Comment is null && string.Equals(l.Line.Text, comment.Code, StringComparison.Ordinal)).ToList();
        var both = text.FindAll(l => comment.Around is null || string.Equals(l.Around, comment.Around, StringComparison.Ordinal));
        var same = (both.Count > 0 ? both : text.FindAll(l => SharesNeighbour(l.Around, comment.Around))).ConvertAll(static l => l.Line);
        var there = string.Equals(comment.Head, head, StringComparison.Ordinal) ? same.Find(l => l.NewNumber == comment.Line) : null;
        comment.Put(there ?? (same is [var only] ? only : null));
        if (comment.On is not null)
        {
            comment.Head = head;
        }
    }

    // True when the line above or the line below is the same, an empty one not counting.
    private static bool SharesNeighbour(string a, string? b)
    {
        var (x, y) = (a.Split('\n'), b?.Split('\n') ?? []);
        return x.Zip(y).Any(static n => n.First.Length > 0 && string.Equals(n.First, n.Second, StringComparison.Ordinal));
    }

    private void Keep(ReviewDraftCommentViewModel comment)
    {
        comment.Changed += (_, _) => Touch();
        _comments.Add(comment);
    }

    private void ShowAdrift(IReadOnlyList<ReviewDraftCommentViewModel> adrift)
    {
        Adrift = adrift;
        OnChanged(nameof(HasAdrift));
    }

    private void Touch()
    {
        OnChanged(nameof(PendingText));
        Changed?.Invoke(this, EventArgs.Empty);
        return stored is { Body.Length: > 0 };
    }
}
