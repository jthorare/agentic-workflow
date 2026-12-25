using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Components;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.NeedsYou;

/// <summary>The card's open actions (<see cref="NeedsYouPageViewModel"/>, continued; api q65): the pull request the selected request is about opens in the browser through the shell's launcher.</summary>
internal sealed partial class NeedsYouPageViewModel
{
    private string? _prLaunchCardId;

    /// <summary>Raised when the card asks to open the pull request the request is about; the shell hands the address to the system.</summary>
    internal event EventHandler<NeedsYouRowEventArgs>? PrRequested;

    /// <summary>Raised when the stalled banner's Retry button asks to read again.</summary>
    internal event EventHandler? RetryRequested;

    /// <summary>Raised when the card asks to open the run that asks its question.</summary>
    internal event EventHandler<NeedsYouRowEventArgs>? RunRequested;

    /// <summary>The pull request link's launch; its failed line shows under the card's link.</summary>
    public LinkLaunch PrLaunch { get; private set; } = new LinkLaunch(NullLauncher.Instance);

    /// <summary>The Copy link control beside a failed pull request launch, with "Copied" feedback and announcement.</summary>
    public CopyAction PrCopy => field ??= new(_clipboard, _clock, Labels.CopyLink, Labels.CopyLink);

    /// <summary>The Rebuild views control shown beside the stalled banner when the catalog offers it.</summary>
    public ControlViewModel? BannerRebuild { get; private set { Set(ref field, value); OnChanged(nameof(HasRebuild)); OnChanged(nameof(ShowBannerRetry)); } }

    /// <summary>True when the stalled banner shows the Rebuild views control.</summary>
    public bool HasRebuild => BannerRebuild is not null;

    /// <summary>True when the stalled banner shows Try again instead of Rebuild views (never while views are actively rebuilding).</summary>
    public bool ShowBannerRetry => _list.IsStalled && !HasRebuild;

    /// <summary>True when the card shows its raw CLI command: only when it has one and no interactive button is shown on the card or action bar.</summary>
    public bool ShowsCardCli => Card is { ShowsCliUpFront: true, AnswersOnRun: false } && !Bar.HasBar && !(Bar.ShowsRowControls && Card.Controls.Any(static c => c.Action.IsReady));

    /// <summary>The banner's Try again label.</summary>
    public string RetryText { get; } = Labels.TryAgain;

    /// <summary>Sets the Rebuild views control for the stalled banner.</summary>
    /// <param name="rebuild">The catalog's RebuildViews control, or null.</param>
    internal void SetRebuild(ControlViewModel? rebuild) => BannerRebuild = rebuild;

    /// <summary>Asks the shell to read the Needs-you list again.</summary>
    internal void Retry() => RetryRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Copies the pull request link that failed to open.</summary>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>A task that completes when copied.</returns>
    internal Task CopyPrLink(CancellationToken cancellationToken) =>
        PrLaunch.HasFailedUrl ? PrCopy.Run(PrLaunch.FailedUrl, cancellationToken) : Task.CompletedTask;

    // Switching to another request drops the previous card's refused link line and Copy link button.
    private void SyncPrLaunch()
    {
        if (!string.Equals(Card?.Id, _prLaunchCardId, StringComparison.Ordinal))
        {
            _prLaunchCardId = Card?.Id;
            PrLaunch.Reset();
        }
    }

    /// <summary>Hands a pull request link to the system and keeps the answer in <see cref="PrLaunch"/>.</summary>
    /// <param name="uri">The pull request.</param>
    /// <returns>A task that ends once the system answered.</returns>
    internal Task OpenPrLink(Uri uri) => PrLaunch.Open(uri, CancellationToken.None);

    /// <summary>Opens the run that asks the selected question.</summary>
    internal void OpenRun()
    {
        if (Card is { AnswersOnRun: true } row)
        {
            RunRequested?.Invoke(this, new NeedsYouRowEventArgs(row.Id));
        }
    }

    /// <summary>Opens the pull request the selected request is about, when it names one.</summary>
    internal void OpenPr()
    {
        if (Card is { HasPr: true } row)
        {
            PrRequested?.Invoke(this, new NeedsYouRowEventArgs(row.Id));
        }
    }
}
