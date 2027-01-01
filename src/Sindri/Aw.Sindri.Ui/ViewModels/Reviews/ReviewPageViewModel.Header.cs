namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The review page's header reset and login prompt (<see cref="ReviewPageViewModel"/>, continued; review page spec §6.3, §16).</summary>
internal sealed partial class ReviewPageViewModel
{
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    /// <summary>"Release 1: both buttons open this PR's review box on GitHub. Your ticks are saved on this head."</summary>
    public string ActionNote => Labels.ReviewActionNote;

    /// <summary>The Reload button's words.</summary>
    public string ReloadText => Labels.ReviewReload;

    /// <summary>"← Reviews", or "← Card".</summary>
    public string BackText => IsFromCard ? Labels.ReviewBackToCard : Labels.ReviewBackButton;

    /// <summary>"Back to Reviews", or "Back to the card".</summary>
    public string BackName => IsFromCard ? Labels.ReviewBackToCardName : Labels.ReviewBackName;

    /// <summary>"Try again".</summary>
    public string TryAgainText => Labels.ReviewTryAgain;

    /// <summary>"Open on GitHub".</summary>
    public string OpenOnGitHubText => Labels.ReviewOpenOnGitHub;

    /// <summary>True when Try again can fix the state: a failed read or an offline uncached page.</summary>
    public bool ShowsTryAgain => State is ReviewPageState.Failed or ReviewPageState.OfflineUncached;

    /// <summary>"Open on GitHub ↗".</summary>
    public string OpenOnGitHubArrowText => Labels.ReviewOpenOnGitHubArrow;
#pragma warning restore CA1822, MA0041

    /// <summary>True when a board card opened the page: Back leads there.</summary>
    internal bool IsFromCard
    {
        get;
        set
        {
            field = value;
            OnChanged(nameof(BackText));
            OnChanged(nameof(BackName));
        }
    }

    /// <summary>Saves the login in the prompt's field; when it is in effect the page is read again.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>When the answer is shown.</returns>
    internal async Task SaveLogin(CancellationToken cancellationToken)
    {
        if (_url is { } url && await Login.Save(url, cancellationToken).ConfigureAwait(true))
        {
            ShowLoading();
            await Read(cached: false, cancellationToken).ConfigureAwait(true);
        }
    }

    // the previous PR's header must not show over the next PR's loading page; the PR's GitHub link comes from repo and number, so every refusal can offer it
    private void ClearHeader()
    {
        (Title, Author, HeadText, Branch, Ref, SettingsText) = (string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
        PrUrl = _repo.Length > 0 ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"https://github.com/{_repo}/pull/{_number}") : string.Empty;
        OwnPrText = string.Empty;
        (IssueKeys, IsDraft, IsYours) = ([], false, false);
        (OfflineText, MovingText) = (null, null);
        (ApproveEnabled, RequestChangesEnabled, CommentEnabled) = (false, false, false);
        BindSubmit(page: null);
        FixTarget = null;
        _behind = false;
        Hold(held: true);
    }
}
