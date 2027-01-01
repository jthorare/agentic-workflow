using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Reviews;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// The box a person writes a review in (parity row 94). One press sends once; a refused or failed send keeps the text; it is sent for the commit on screen,
/// and not at all when that changed since the box was opened.
/// </summary>
internal sealed class ReviewSubmitViewModel(ISindriApi api, Preferences? preferences) : ObservableObject
{
    private static readonly string[] _state = [nameof(CanSend), nameof(IsOpen), nameof(Heading), nameof(Hint), nameof(Status), nameof(HasStatus), nameof(IsSending)];

    private ReviewSubmitTarget? _target;
    private string _openedHead = string.Empty;
    private string _clientId = string.Empty;
    private string _firstTry = string.Empty;
    private string _pull = string.Empty;
    private bool _loading;
    private string _verdict = "comment";

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    public string SendText => Labels.ReviewSubmitSend;

    public string CancelText => Labels.ReviewSubmitCancel;
#pragma warning restore CA1822, MA0041

    public bool IsOpen { get; private set; }

    public bool IsSending { get; private set; }

    public string Status { get; private set; } = string.Empty;

    public bool HasStatus => Status.Length > 0;

    public string Heading => _target is { } t ? Labels.ReviewSubmitHeading(_verdict, t.Sha7) : string.Empty;

    public string Hint => string.Equals(_verdict, "approve", StringComparison.Ordinal) ? Labels.ReviewSubmitOptional : Labels.ReviewSubmitRequired;

    public string Body
    {
        get;
        set
        {
            if (!string.Equals(field, value, StringComparison.Ordinal))
            {
                Set(ref field, value ?? string.Empty);
                Keep();
                OnChanged(nameof(CanSend));
            }
        }
    } = string.Empty;

    /// <summary>False while a send is on its way, while the page's commit may be old, and when the verdict needs a text and has none.</summary>
    public bool CanSend => _target is not null && !IsSending && (string.Equals(_verdict, "approve", StringComparison.Ordinal) || !string.IsNullOrWhiteSpace(Body));

    /// <summary>A review arrived on GitHub.</summary>
    internal event EventHandler? Sent;

    /// <summary>Points the box at the pull request on screen; null while its commit may be old. The text of another pull request is put away.</summary>
    internal async Task Bind(ReviewSubmitTarget? target, string pull, CancellationToken cancellationToken)
    {
        var same = string.Equals(_pull, pull, StringComparison.Ordinal);
        _target = target;
        if (same)
        {
            Changed();
            return;
        }

        _pull = pull;
        (IsOpen, Status, _clientId, _firstTry, _openedHead) = (false, string.Empty, string.Empty, string.Empty, string.Empty);
        _loading = true;
        Body = string.Empty;
        _loading = false;
        Changed();
        await Restore(pull, cancellationToken).ConfigureAwait(true);
    }

    internal void Open(string verdict)
    {
        if (_target is not { } target)
        {
            return;
        }

        (_verdict, IsOpen, Status) = (verdict, true, string.Empty);
        if (_openedHead.Length == 0 || Body.Length == 0)
        {
            _openedHead = target.Head;
        }

        // why: an empty box keeps nothing; it must not drop a stored draft that is still being read
        if (Body.Length > 0)
        {
            Keep();
        }

        Changed();
    }

    /// <summary>Closes the box; the text stays.</summary>
    internal void Close()
    {
        IsOpen = false;
        Changed();
    }

    internal async Task Send(CancellationToken cancellationToken)
    {
        if (!CanSend || _target is not { } target)
        {
            return;
        }

        if (!string.Equals(_openedHead, target.Head, StringComparison.Ordinal))
        {
            (_openedHead, Status) = (target.Head, Labels.ReviewSubmitMoved);
            Keep();
            Changed();
            return;
        }

        if (_clientId.Length == 0)
        {
            (_clientId, _firstTry) = (Guid.NewGuid().ToString("N"), Body.Trim());
        }

        (IsSending, Status) = (true, Labels.ReviewSubmitSending);
        Keep();
        Changed();
        var pull = _pull;
        var send = new SubmitPullReviewSend(target.Head, _verdict, Body.Trim(), _clientId);
        var answer = await api.SubmitPullReview(target.Api, target.Repo, target.Number, send, cancellationToken).ConfigureAwait(true);
        IsSending = false;
        Told(pull, answer);
    }

    // why: the answer may arrive after the person moved to another pull request; it then only touches the stored draft of its own
    private void Told(string pull, Aw.Kernel.Result<SubmitPullReviewResult> answer)
    {
        var shown = string.Equals(pull, _pull, StringComparison.Ordinal);
        if (answer.IsSuccess)
        {
            _ = preferences?.Update(p => p.WithReviewDraft(pull, draft: null));
        }

        if (!shown)
        {
            Changed();
            return;
        }

        if (answer.IsError)
        {
            Status = ReviewSubmitErrors.Describe(answer.Error);
        }
        else
        {
            // why: GitHub keeps the words of the first try, so words changed since then stay in the box
            var changed = answer.Value.Already && !string.Equals(Body.Trim(), _firstTry, StringComparison.Ordinal);
            _loading = true;
            Body = changed ? Body : string.Empty;
            _loading = false;
            (_clientId, _firstTry, _openedHead) = (string.Empty, string.Empty, string.Empty);
            (IsOpen, Status) = (changed, changed ? Labels.ReviewSubmitAlready : Labels.ReviewSubmitSent);
            Sent?.Invoke(this, EventArgs.Empty);
        }

        Changed();
    }

    private void Keep()
    {
        if (_loading || _pull.Length == 0)
        {
            return;
        }

        var (pull, draft) = (_pull, Body.Length == 0 && _clientId.Length == 0 ? null : new ReviewDraftPrefs(Body, _verdict, _clientId, _openedHead, _firstTry));
        _ = preferences?.Update(p => p.WithReviewDraft(pull, draft));
    }

    private async Task Restore(string pull, CancellationToken cancellationToken)
    {
        if (preferences is null)
        {
            return;
        }

        try
        {
            await preferences.Flush().ConfigureAwait(true);
            var stored = await preferences.Load(cancellationToken).ConfigureAwait(true);
            if (!string.Equals(pull, _pull, StringComparison.Ordinal) || Body.Length > 0 || stored.ReviewsDrafts?.GetValueOrDefault(pull) is not { } draft)
            {
                return;
            }

            (_verdict, _clientId, _openedHead, _firstTry) = (draft.Verdict, draft.ClientId, draft.Head, draft.FirstTry);
            _loading = true;
            Body = draft.Body;
            _loading = false;
            IsOpen = draft.Body.Length > 0;
            Changed();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // why: a draft is a convenience; the page works without the file
        }
    }

    private void Changed()
    {
        foreach (var name in _state)
        {
            OnChanged(name);
        }
    }
}
