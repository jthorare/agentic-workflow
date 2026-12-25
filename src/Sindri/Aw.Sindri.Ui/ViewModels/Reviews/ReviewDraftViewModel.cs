using Aw.Sindri.Ui.Api.Reviews;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One PR's review before GitHub has it (issue 3099): the text, the line comments and how the last send ended. Words leave it only when GitHub has them or the person removes them.</summary>
internal sealed partial class ReviewDraftViewModel : ObservableObject
{
    private readonly List<ReviewDraftCommentViewModel> _comments = [];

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

    /// <summary>True when the send buttons can be pressed.</summary>
    public bool IsIdle => IsBound && !IsSending;

    /// <summary>The comments whose line the diff no longer has.</summary>
    public IReadOnlyList<ReviewDraftCommentViewModel> Adrift { get; private set => Set(ref field, value); } = [];

    /// <summary>True when a comment lost its line.</summary>
    public bool HasAdrift => Adrift.Count > 0;

    /// <summary>The words or the send's id changed.</summary>
    internal event EventHandler? Changed;

    /// <summary>The comment on <paramref name="line"/>, a new empty one when it has none.</summary>
    internal ReviewDraftCommentViewModel On(string path, ReviewDiffLineViewModel line)
    {
        if (line.Comment is { } there)
        {
            return there;
        }

        var made = new ReviewDraftCommentViewModel(new ReviewDraftCommentPrefs(path, line.NewNumber ?? 0, line.Text, string.Empty));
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

    /// <summary>Puts each comment under its line of the diff as read now: the same number and text, else the one line of the file with that text.</summary>
    internal void Attach(IEnumerable<ReviewDiffFileViewModel> files)
    {
        var lines = files.SelectMany(static f => f.Hunks.SelectMany(static h => h.Lines).Where(static l => l.NewNumber is not null).Select(l => (f.Path, Line: l)))
            .ToLookup(static l => l.Path, static l => l.Line, StringComparer.Ordinal);
        _ = _comments.RemoveAll(static c => !c.IsWritten);
        foreach (var comment in _comments)
        {
            var same = lines[comment.Path].Where(l => l.Comment is null && string.Equals(l.Text, comment.Code, StringComparison.Ordinal)).ToList();
            comment.Put(same.Find(l => l.NewNumber == comment.Line) ?? (same is [var only] ? only : null));
        }

        ShowAdrift([.. _comments.Where(static c => c.On is null)]);
        OnChanged(nameof(PendingText));
    }

    /// <summary>What a restart needs; null when there is nothing to keep.</summary>
    internal ReviewDraftPrefs? Stored()
    {
        var comments = _comments.Where(static c => c.IsWritten).Select(static c => c.Stored()).ToList();
        return Body.Length == 0 && comments.Count == 0 && _tries.Count == 0 ? null : new ReviewDraftPrefs(Body, comments, _tries.Count == 0 ? null : [.. _tries]);
    }

    /// <summary>The stored draft was read after all: its words go before the ones typed since.</summary>
    internal void Recover(ReviewDraftPrefs? stored)
    {
        IsUnread = false;
        _tries.InsertRange(0, stored?.Tries ?? []);
        if (stored is { Body.Length: > 0 })
        {
            Body = Body.Length == 0 ? stored.Body : stored.Body + "\n" + Body;
        }

        Changed?.Invoke(this, EventArgs.Empty);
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
    }
}
