using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>
/// One thread on the comment panel (<see cref="ThreadedCommentPanelViewModel"/>): its first comment, the replies under it and its own reply box. The box has its
/// own client id, made at its first character and sent again by Retry, so a reply is never posted twice; a refused reply keeps its text. Once a send has no answer the
/// box stays locked with Retry until the reply is posted or discarded. The panel keeps the same thread object across re-reads of the issue, so a reply being typed survives them.
/// </summary>
internal sealed partial class CommentThreadViewModel : ObservableObject
{
    private const int ReplyCap = 65_536;

    private readonly ThreadedCommentPanelViewModel _panel;
    private readonly ISindriApi _api;
    private string? _clientId;
    private bool _dropped;

    internal CommentThreadViewModel(ThreadedCommentPanelViewModel panel, ISindriApi api, string rootId)
    {
        (_panel, _api, RootId) = (panel, api, rootId);
    }

    /// <summary>The Linear id of the thread's first comment: the parent a reply is sent with.</summary>
    public string RootId { get; }

    /// <summary>The first comment; null when it is older than the comments that were read.</summary>
    public LinearCommentViewModel? Head
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasHead));
            OnChanged(nameof(ReplyName));
        }
    }

    /// <summary>True when the first comment is shown.</summary>
    public bool HasHead => Head is not null;

    /// <summary>The replies, oldest first.</summary>
    public IReadOnlyList<LinearCommentViewModel> Replies
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasReplies));
        }
    } = [];

    /// <summary>True when the thread has replies.</summary>
    public bool HasReplies => Replies.Count > 0;

    /// <summary>The thread as read aloud: "Thread by Sam Lee, 2 replies".</summary>
    public string Name { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The line over replies whose first comment is not loaded.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string EarlierText => Labels.LinearThreadEarlier;

    /// <summary>The Reply button's text.</summary>
    public string ReplyButtonText => Labels.LinearReply;

    /// <summary>The Cancel button's text.</summary>
    public string CancelText => Labels.Cancel;

    /// <summary>The Retry button's text.</summary>
    public string RetryText => Labels.LinearRetry;

    /// <summary>The Discard button's text, beside Retry.</summary>
    public string DiscardText => Labels.LinearDiscardReply;

    /// <summary>The line beside Discard: the reply may have landed.</summary>
    public string DiscardNote => Labels.LinearReplyDiscardNote;

    /// <summary>The reply box's placeholder.</summary>
    public string ReplyPlaceholder => Labels.LinearReplyPlaceholder;
#pragma warning restore CA1822, MA0041

    /// <summary>The Reply button's and the reply box's accessible name: "Reply to Sam Lee".</summary>
    public string ReplyName => Labels.LinearReplyTo(Head?.Author ?? string.Empty);

    /// <summary>True when the owner may reply (the issue takes writes).</summary>
    public bool Allowed
    {
        get;
        internal set
        {
            Set(ref field, value);
            NotifyReply();
        }
    }

    /// <summary>True while the reply box is open.</summary>
    public bool IsReplying
    {
        get;
        private set
        {
            Set(ref field, value);
            NotifyReply();
        }
    }

    /// <summary>The reply being typed.</summary>
    public string ReplyText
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

            if (!IsLocked)
            {
                ReplyError = string.Empty;
                if (value.Length > 0)
                {
                    ReplyStatus = string.Empty;   // "Replied" is about the last reply, not the one being typed
                }
            }

            NotifyReply();
            _panel.DraftChanged();
        }
    } = string.Empty;

    /// <summary>True while a reply is out.</summary>
    public bool IsPosting
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(PostText));
        }
    }

    /// <summary>The box's Post button: "Reply", "Sending…" while the reply is out.</summary>
    public string PostText => IsPosting ? Labels.LinearSending : Labels.LinearReply;

    /// <summary>The thread's polite line: Replied, or Retry?; empty when none.</summary>
    public string ReplyStatus
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasReplyStatus));
        }
    } = string.Empty;

    /// <summary>True when the polite line has words.</summary>
    public bool HasReplyStatus => ReplyStatus.Length > 0;

    /// <summary>The banner for a refused reply; empty when none.</summary>
    public string ReplyError
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasReplyError));
        }
    } = string.Empty;

    /// <summary>True when the reply banner shows.</summary>
    public bool HasReplyError => ReplyError.Length > 0;

    /// <summary>The line under an over-long reply; empty when it fits.</summary>
    public string ReplyNote => ReplyText.Length > ReplyCap ? Labels.LinearCommentCap : string.Empty;

    /// <summary>True when the note under the box shows.</summary>
    public bool HasReplyNote => ReplyNote.Length > 0;

    /// <summary>True when the Reply button shows: the owner may reply and the box is closed.</summary>
    public bool ShowsReplyButton => Allowed && !IsReplying;

    /// <summary>True when the reply box shows. A typed or unconfirmed reply stays on screen also when the issue stops taking writes: only the owner drops it.</summary>
    public bool ShowsReplyBox => IsReplying && (Allowed || IsUnknown || HasDraft);

    /// <summary>True when the box takes typing: no reply is out or unknown.</summary>
    public bool CanType => Allowed && !IsLocked;

    /// <summary>True when Post works: something other than spaces is typed, within the cap, and the box takes typing.</summary>
    public bool CanPost => CanType && IsReplying && HasDraft && ReplyText.Length <= ReplyCap;

    /// <summary>True after a reply with no answer, until it is posted or discarded: Retry sends the same client id and text, and Discard sits beside it.</summary>
    public bool CanRetry => IsUnknown && !IsPosting;

    /// <summary>True when Cancel works: no reply is out or unknown.</summary>
    public bool CanCancel => !IsLocked;

    /// <summary>True when Cancel shows: an unconfirmed reply has Discard instead, which says what it can't undo.</summary>
    public bool ShowsCancel => !IsUnknown;

    /// <summary>True when a reply is typed and not posted.</summary>
    internal bool HasDraft => !string.IsNullOrWhiteSpace(ReplyText);

    /// <summary>True while a reply is out or its outcome is unknown.</summary>
    internal bool IsLocked => IsPosting || IsUnknown;

    /// <summary>True once a send had no answer, so the reply may be in Linear: a refused Retry says nothing about that first send and changes nothing here.</summary>
    internal bool IsUnknown { get; private set; }

    /// <summary>Opens the reply box and asks for focus in it.</summary>
    internal void StartReply()
    {
        if (!Allowed || IsReplying)
        {
            return;
        }

        ReplyStatus = string.Empty;
        IsReplying = true;
        _panel.Focus(this, CommentThreadFocus.ReplyBox);
    }

    /// <summary>Closes the reply box and drops what was typed. Nothing happens while a reply is out or unknown.</summary>
    internal void CancelReply()
    {
        if (IsReplying && !IsLocked)
        {
            Close();
        }
    }

    /// <summary>Drops an unconfirmed reply and closes the box. Nothing is sent: the reply may already be in Linear, and the line beside the button says so.</summary>
    internal void DiscardReply()
    {
        if (CanRetry)
        {
            Close();
        }
    }

    /// <summary>Posts the reply with the thread's first comment as its parent. Nothing happens when Post is off.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that ends when the answer has been drawn.</returns>
    internal Task Post(CancellationToken cancellationToken) => CanPost && _clientId is { } id ? Send(id, ReplyText, cancellationToken) : Task.CompletedTask;

    /// <summary>After a reply with no answer: sends it again with the same client id.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that ends when the answer has been drawn.</returns>
    internal Task Retry(CancellationToken cancellationToken) => CanRetry && _clientId is { } id ? Send(id, ReplyText, cancellationToken) : Task.CompletedTask;

    /// <summary>Draws the thread's comments again; the reply box is left as it is.</summary>
    /// <param name="head">The first comment, or null.</param>
    /// <param name="replies">The replies, oldest first.</param>
    internal void Show(LinearCommentViewModel? head, IReadOnlyList<LinearCommentViewModel> replies)
    {
        (Head, Replies) = (head, replies);
        Name = Labels.LinearThread(head?.Author ?? string.Empty, replies.Count);
    }

    /// <summary>Drops the reply box's state: the typed text, the client id, the lines under it.</summary>
    internal void Reset()
    {
        (_clientId, IsUnknown) = (null, false);
        IsPosting = false;
        (ReplyStatus, ReplyError) = (string.Empty, string.Empty);
        ReplyText = string.Empty;
        IsReplying = false;
    }

    /// <summary>The panel moved to another issue: an answer still on its way is ignored.</summary>
    internal void Drop() => _dropped = true;

    private void Close()
    {
        Reset();
        _panel.DraftChanged();
        _panel.Focus(this, CommentThreadFocus.ReplyButton);
    }

    private void NotifyReply()
    {
        OnChanged(nameof(ShowsReplyButton));
        OnChanged(nameof(ShowsReplyBox));
        OnChanged(nameof(CanType));
        OnChanged(nameof(CanPost));
        OnChanged(nameof(CanRetry));
        OnChanged(nameof(CanCancel));
        OnChanged(nameof(ShowsCancel));
        OnChanged(nameof(ReplyNote));
        OnChanged(nameof(HasReplyNote));
    }
}
