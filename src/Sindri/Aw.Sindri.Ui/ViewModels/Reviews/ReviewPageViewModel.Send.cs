namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The PR's text, the unsent review and its send (<see cref="ReviewPageViewModel"/>, continued; issue 3099).</summary>
internal sealed partial class ReviewPageViewModel
{
    private static readonly TimeSpan _typingPause = TimeSpan.FromMilliseconds(500);
    private readonly Dictionary<string, ReviewDraftViewModel> _drafts = new(StringComparer.Ordinal);
    private ReviewDraftViewModel? _unsaved;
    private int _typed;
    private string _head = string.Empty;

    /// <summary>The shown PR's unsent review. A newer read of the page keeps it.</summary>
    public ReviewDraftViewModel Draft { get; private set => Set(ref field, value); } = new(string.Empty);

    /// <summary>The PR's own text; empty when it has none.</summary>
    public string PrText
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasPrText));
        }
    } = string.Empty;

    /// <summary>True when the PR has a text.</summary>
    public bool HasPrText => PrText.Length > 0;

    /// <summary>Opens the comment on a line of the head's version and moves focus to it; a removed line takes none.</summary>
    internal void Comment(ReviewDiffLineViewModel line)
    {
        if (line.NewNumber is null || !Draft.IsBound)
        {
            return;
        }

        var file = Diff.Groups.SelectMany(static g => g.Files).First(f => string.Equals(f.Path, line.Path, StringComparison.Ordinal));
        _ = Draft.On(file, line, _head);
        Focus = new ReviewFocus(ReviewFocusRegion.Comment, line.Key);
    }

    /// <summary>Esc in a comment's box: focus goes back to the line, and an empty comment goes away.</summary>
    internal void LeaveComment(ReviewDraftCommentViewModel comment)
    {
        var line = comment.On;
        if (!comment.IsWritten)
        {
            Draft.Remove(comment);
        }

        Focus = line is null ? Focus : new ReviewFocus(ReviewFocusRegion.DiffLine, line.Key);
    }

    /// <summary>Removes an unsent comment; focus goes back to its line.</summary>
    internal void RemoveComment(ReviewDraftCommentViewModel comment)
    {
        var line = comment.On;
        Draft.Remove(comment);
        if (line is not null)
        {
            Focus = ReviewFocus.None;   // why: the same focus as before would not be noticed
            Focus = new ReviewFocus(ReviewFocusRegion.DiffLine, line.Key);
        }
    }

    /// <summary>Sends the draft as one review. A press while one is on its way does nothing.</summary>
    /// <param name="verdict">approve, request-changes or comment.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>When the answer is shown.</returns>
    internal async Task SendReview(string verdict, CancellationToken cancellationToken)
    {
        var draft = Draft;
        if (draft.IsUnread && await ReadBack(draft).ConfigureAwait(true))
        {
            return;   // why: nothing is sent that the person has not seen
        }

        if (_url is not { } url || !MaySend(draft, verdict) || draft.Begin(verdict, _head) is not { } send)
        {
            return;
        }

        var (repo, number) = (_repo, _number);
        var again = false;
        draft.IsSending = true;
        try
        {
            await KeepDraft(draft).ConfigureAwait(true);   // why: the id is on disk before the review leaves
            again = draft.Answered(send, await _api.SendReview(url, repo, number, send, cancellationToken).ConfigureAwait(true));
        }
        finally
        {
            draft.IsSending = false;
        }

        await KeepDraft(draft).ConfigureAwait(true);
        if (again && ReferenceEquals(draft, Draft))
        {
            await Read(cancellationToken).ConfigureAwait(true);
        }
    }

    private bool MaySend(ReviewDraftViewModel draft, string verdict) =>
        State == ReviewPageState.Ready && draft.IsIdle && (!IsYours || string.Equals(verdict, "comment", StringComparison.Ordinal));

    /// <summary>Writes what was typed and not saved yet (leaving the page, the app ending).</summary>
    internal Task SaveDraft() => _unsaved is { } draft ? KeepDraft(draft) : _preferences?.Flush() ?? Task.CompletedTask;

    private void BindDraft(string head)
    {
        _head = head;
        if (!_drafts.TryGetValue(PullKey, out var draft))
        {
            draft = new ReviewDraftViewModel(PullKey, _storedDraft) { IsUnread = _viewedUnread };
            draft.Changed += (_, _) => SaveSoon(draft);
            _drafts[PullKey] = draft;
        }
        else if (draft.IsUnread && !_viewedUnread)
        {
            _ = draft.Recover(_storedDraft);
        }

        Draft = draft;
        PlaceComments(draft);
    }

    private void PlaceComments(ReviewDraftViewModel draft)
    {
        if (Diff.State is ReviewPanelState.Ready or ReviewPanelState.Empty)
        {
            draft.Attach(Diff.Groups.SelectMany(static g => g.Files), _head);
        }
        else
        {
            draft.Detach();
        }
    }

    // why: each write rewrites and syncs the whole preferences file, so typing waits for a pause
    private void SaveSoon(ReviewDraftViewModel draft)
    {
        if (_unsaved is { } other && !ReferenceEquals(other, draft))
        {
            _ = KeepDraft(other);
        }

        _unsaved = draft;
        _ = SaveAfterPause(++_typed);
    }

    private async Task SaveAfterPause(int turn)
    {
        await Task.Delay(_typingPause, Clock, CancellationToken.None).ConfigureAwait(true);
        if (turn == _typed)
        {
            await SaveDraft().ConfigureAwait(true);
        }
    }

    // A draft whose stored words could not be read gets them now, before anything is written over them or sent.
    private async Task<bool> ReadBack(ReviewDraftViewModel draft)
    {
        if (_preferences is null)
        {
            return false;
        }

        try
        {
            var stored = await _preferences.Load(CancellationToken.None).ConfigureAwait(true);
            var words = draft.IsUnread && draft.Recover(stored.ReviewsDrafts?.GetValueOrDefault(draft.Key));
            if (ReferenceEquals(draft, Draft))
            {
                PlaceComments(draft);
            }

            return words;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private async Task KeepDraft(ReviewDraftViewModel draft)
    {
        if (ReferenceEquals(_unsaved, draft))
        {
            _unsaved = null;
        }

        if (draft.IsUnread)
        {
            _ = await ReadBack(draft).ConfigureAwait(true);
        }

        if (draft.IsUnread || _preferences is null)
        {
            return;
        }

        var (key, stored) = (draft.Key, draft.Stored());
        await _preferences.Update(p => p with { ReviewsDrafts = Platform.ReviewDraftPrefs.With(p.ReviewsDrafts, key, stored) }).ConfigureAwait(true);
    }
}
