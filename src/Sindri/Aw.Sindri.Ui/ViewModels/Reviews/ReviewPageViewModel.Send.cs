namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The PR's text, the unsent review and its send (<see cref="ReviewPageViewModel"/>, continued; issue 3099).</summary>
internal sealed partial class ReviewPageViewModel
{
    private readonly Dictionary<string, ReviewDraftViewModel> _drafts = new(StringComparer.Ordinal);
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

    /// <summary>Sends the draft as one review. A press while one is on its way does nothing.</summary>
    /// <param name="verdict">approve, request-changes or comment.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>When the answer is shown.</returns>
    internal async Task SendReview(string verdict, CancellationToken cancellationToken)
    {
        var draft = Draft;
        var allowed = !IsYours || string.Equals(verdict, "comment", StringComparison.Ordinal);
        if (_url is not { } url || State != ReviewPageState.Ready || !draft.IsIdle || !allowed || draft.Begin(verdict, _head) is not { } send)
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

    /// <summary>Writes what was typed and not saved yet (leaving the page, the app ending).</summary>
    internal Task SaveDraft() => _preferences?.Flush() ?? Task.CompletedTask;

    private void BindDraft(string head)
    {
        _head = head;
        if (!_drafts.TryGetValue(PullKey, out var draft))
        {
            draft = new ReviewDraftViewModel(PullKey, _storedDraft);
            draft.Changed += (_, _) => _ = KeepDraft(draft);
            _drafts[PullKey] = draft;
        }

        Draft = draft;
    }

    private Task KeepDraft(ReviewDraftViewModel draft)
    {
        var (key, stored) = (draft.Key, draft.Stored());
        return _preferences?.Update(p => p with { ReviewsDrafts = Platform.ReviewDraftPrefs.With(p.ReviewsDrafts, key, stored) }) ?? Task.CompletedTask;
    }
}
