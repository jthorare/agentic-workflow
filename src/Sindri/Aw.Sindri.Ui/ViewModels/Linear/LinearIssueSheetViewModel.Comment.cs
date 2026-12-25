using Aw.Sindri.Ui.Api.Linear;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>
/// The sheet's comment box (<see cref="LinearIssueSheetViewModel"/>, continued; Linear hub spec §3, "Issue sheet, Post comment"): separate from the form, with its own Post
/// (⌘Enter) and its own client id, made at the box's first character and sent again by Retry. Typed text counts as unsaved for the discard question. Once a send has no
/// answer the box stays locked with Retry until the comment is posted or discarded.
/// </summary>
internal sealed partial class LinearIssueSheetViewModel
{
    private const int CommentCap = 65_536;

    private string? _clientId;

    /// <summary>The comment being typed.</summary>
    public string CommentText
    {
        get;
        set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            var wasEmpty = field.Length == 0;
            Set(ref field, value);
            if (wasEmpty && value.Length > 0 && _clientId is null)
            {
                _clientId = Guid.NewGuid().ToString();
            }

            if (!IsCommentLocked)
            {
                CommentError = string.Empty;
                if (value.Length > 0)
                {
                    CommentStatus = string.Empty;   // "Posted" is about the last comment, not the one being typed
                }
            }

            NotifyComment();
            SettleQuestion();
        }
    } = string.Empty;

    /// <summary>True when the box takes typing: the owner may write and no comment is out or unknown.</summary>
    public bool CanComment => CanEdit && !IsCommentLocked;

    /// <summary>True when Post works: something other than spaces is typed, within the cap, and the box takes typing.</summary>
    public bool CanPost => CanComment && HasCommentText && CommentText.Length <= CommentCap;

    /// <summary>The Post button's text: "Sending…" once a post has been out 300 ms.</summary>
    public string PostText { get; private set => Set(ref field, value); } = Labels.LinearPost;

    /// <summary>True while a comment is out.</summary>
    public bool IsPosting { get; private set => Set(ref field, value); }

    /// <summary>The box's polite line: Posted, Checking or Retry?; empty when none.</summary>
    public string CommentStatus
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasCommentStatus));
        }
    } = string.Empty;

    /// <summary>True when the box's polite line has words.</summary>
    public bool HasCommentStatus => CommentStatus.Length > 0;

    /// <summary>The banner for a refused comment; empty when none.</summary>
    public string CommentError
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasCommentError));
        }
    } = string.Empty;

    /// <summary>True when the comment banner shows.</summary>
    public bool HasCommentError => CommentError.Length > 0;

    /// <summary>The line under an over-long comment; empty when it fits.</summary>
    public string CommentNote => CommentText.Length > CommentCap ? Labels.LinearCommentCap : string.Empty;

    /// <summary>True when the note under the box shows.</summary>
    public bool HasCommentNote => CommentNote.Length > 0;

    /// <summary>True after a comment with no answer, until it is posted or discarded: Retry sends the same client id and text, and Discard sits beside it.</summary>
    public bool CanRetryComment => CommentUnknown && !IsPosting;

    /// <summary>The box's accessible name.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string CommentName => Labels.LinearCommentName;

    /// <summary>The box's placeholder.</summary>
    public string CommentPlaceholder => Labels.LinearCommentPlaceholder;

    /// <summary>The Discard button's text, beside Retry.</summary>
    public string DiscardCommentText => Labels.LinearDiscardComment;

    /// <summary>The line beside Discard: the comment may have landed.</summary>
    public string DiscardCommentNote => Labels.LinearCommentDiscardNote;
#pragma warning restore CA1822, MA0041

    /// <summary>True when anything would be lost by leaving: a changed field or typed comment text.</summary>
    public bool HasUnsaved => HasChanges || HasCommentText || Threads.HasDraft;

    // True once a send had no answer, so the comment may be in Linear: a refused Retry says nothing about that first send and changes nothing here.
    private bool CommentUnknown { get; set; }

    private bool IsCommentLocked => IsPosting || CommentUnknown;

    private bool HasCommentText => !string.IsNullOrWhiteSpace(CommentText);

    /// <summary>Posts the comment (the Post button, ⌘Enter in the box). Nothing happens when Post is off.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that ends when the answer has been drawn.</returns>
    internal Task Post(CancellationToken cancellationToken) => CanPost && _clientId is { } id ? SendComment(id, CommentText, cancellationToken) : Task.CompletedTask;

    /// <summary>After a comment with no answer: sends it again with the same client id.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that ends when the answer has been drawn.</returns>
    internal Task RetryComment(CancellationToken cancellationToken) => CanRetryComment && _clientId is { } id ? SendComment(id, CommentText, cancellationToken) : Task.CompletedTask;

    /// <summary>Drops an unconfirmed comment and hands the box back. Nothing is sent: the comment may already be in Linear, and the line beside the button says so.</summary>
    internal void DiscardComment()
    {
        if (!CanRetryComment)
        {
            return;
        }

        ResetComment();
        NotifyComment();
        SettleQuestion();
        FocusRequested?.Invoke(this, new ValueEventArgs<LinearIssueFocus>(LinearIssueFocus.CommentBox));
    }

    // Every typed comment and reply goes: another issue took the sheet, or the discard question's Discard.
    private void ClearComment()
    {
        ResetComment();
        Threads.Discard();
        NotifyComment();
    }

    // The comment box's own state goes: the comment was posted, or it was dropped.
    private void ResetComment()
    {
        (_clientId, CommentUnknown) = (null, false);
        (IsPosting, PostText) = (false, Labels.LinearPost);
        (CommentStatus, CommentError) = (string.Empty, string.Empty);
        CommentText = string.Empty;
    }

    /// <summary>Re-words every comment's age from the clock now (the shell's one-second beat calls it).</summary>
    internal void Age()
    {
        if (!IsShown || _comments.Count == 0)
        {
            return;
        }

        var now = _clock.GetUtcNow();
        var changed = Comments.Count != _comments.Count;
        for (var i = 0; !changed && i < _comments.Count; i++)
        {
            changed = !string.Equals(Comments[i].When, Labels.AgoWords(now - _comments[i].CreatedAt), StringComparison.Ordinal);
        }

        if (!changed)
        {
            return;
        }

        Comments = [.. _comments.Select(c => Comment(c, now))];
        Threads.Age();
    }

    // The newest comment goes first; one already held under the same id (a re-read brought it meanwhile) is replaced.
    private void Add(LinearComment comment) =>
        _comments = [comment, .. _comments.Where(c => !string.Equals(c.Id, comment.Id, StringComparison.Ordinal))];

    // The flat list, newest first, and the same comments as threads.
    private void DrawComments(string team)
    {
        var now = _clock.GetUtcNow();
        Comments = [.. _comments.Select(c => Comment(c, now))];
        if (_url is { } url)
        {
            Threads.Load(url, Key, team, _comments, Open);
        }
    }

    private LinearCommentViewModel Comment(LinearComment c, DateTimeOffset now) =>
        new(UntrustedText.Line(c.Author.Name), Labels.AgoWords(now - c.CreatedAt), LinearText.Lines(c.Body, Open), c.Sindri);

    private ThreadedCommentPanelViewModel NewThreads()
    {
        var threads = new ThreadedCommentPanelViewModel(Api, _clock) { CanReply = CanEdit };
        threads.Posted += (_, e) =>
        {
            // The panel has drawn the reply in its thread already: only the flat list follows.
            Add(e.Value);
            var now = _clock.GetUtcNow();
            Comments = [.. _comments.Select(c => Comment(c, now))];
        };
        threads.DraftsChanged += (_, _) =>
        {
            NotifyComment();
            SettleQuestion();
        };
        return threads;
    }

    private void NotifyComment()
    {
        OnChanged(nameof(CanComment));
        OnChanged(nameof(CanPost));
        OnChanged(nameof(CanRetryComment));
        OnChanged(nameof(CommentNote));
        OnChanged(nameof(HasCommentNote));
        OnChanged(nameof(HasUnsaved));
        OnChanged(nameof(DiscardBody));
    }
}
