using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The Linear issue sheet in the shell (<see cref="ShellViewModel"/>, continued; Linear hub spec §3): a deep link, a Work → Linear row or strip row, or a review header chip opens it; Home and the tray say how many issues changed.</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The Linear issue sheet.</summary>
    public LinearIssueSheetViewModel IssueSheet { get; private set; }

    /// <summary>The write-access banner's Connect asked for Settings → Connections → Linear (raised as Settings opens on it).</summary>
    internal event EventHandler? LinearConnectRequested;

    /// <summary>True when the sheet's subject is a Linear issue.</summary>
    public bool IsIssueSheet => SheetLink?.Kind == DeepLinkKind.Issue;

    /// <summary>
    /// Home's Linear changes line (#5225): "3 Linear issues with changes not marked seen", or "Linear changes didn't load" when the read failed and no earlier count is held;
    /// null when the read answered and none are new. It opens Work on the Linear view.
    /// </summary>
    public string? LinearNewLine => Linear.NewCount > 0 ? Labels.LinearNewLine(Linear.NewCount) : Linear.StripFailed ? Labels.LinearNewFailed : null;

    /// <summary>True when Home draws the Linear line.</summary>
    public bool HasLinearNewLine => LinearNewLine is not null;

    /// <summary>"cached, last read 10:05" while the last read of the changes failed and the count is an earlier read's; empty when the count is the last read's answer.</summary>
    public string LinearNewCached => Linear is { StripFailed: true, NewCount: > 0, SinceReadAt: { } at }
        ? Labels.LinearNewCached(TimeZoneInfo.ConvertTime(at, _clock.LocalTimeZone).ToString("HH:mm", CultureInfo.InvariantCulture))
        : string.Empty;

    /// <summary>True while the last read of the changes failed: Home draws Retry beside the line.</summary>
    public bool CanRetryLinearNew => Linear.StripFailed;

    /// <summary>The line's name for a screen reader: where it goes, its words and the cached note.</summary>
    public string LinearNewName => LinearNewLine is { } line ? Labels.LinearNewName(line, LinearNewCached) : string.Empty;

    /// <summary>Retry beside Home's Linear changes line: reads the changes again (and Work's list while Work is shown).</summary>
    /// <returns>A task that completes when the read is shown.</returns>
    internal Task RetryLinearNew() => Health.ApiUrl() is { } url ? Linear.Refresh(url, CancellationToken.None) : Task.CompletedTask;

    /// <summary>Home's Linear line: Work, on the Linear view.</summary>
    internal void OpenLinear()
    {
        Linear.Choose(linear: true);
        GoTo(PageId.Work);
    }

    [MemberNotNull(nameof(IssueSheet))]
    private void InitIssueSheet(ILauncher launcher)
    {
        IssueSheet = new LinearIssueSheetViewModel(_api, launcher, _clock);
        Health.Follow((url, token) => IsIssueSheet && IsSheetOpen ? IssueSheet.Refresh(url, token) : Task.CompletedTask);
        Linear.IssueRequested += (_, e) => OpenIssue(e.Key);
        ReviewPage.IssueRequested += (_, e) => OpenIssue(e.Key);
        IssueSheet.PrRequested += (_, e) =>
        {
            if (!IssueSheet.Leaving(then: () => OpenReviewPage(e.Repo, e.Number)))
            {
                OpenReviewPage(e.Repo, e.Number);
            }
        };
        IssueSheet.ConnectRequested += (_, _) =>
        {
            LinearConnectRequested?.Invoke(this, EventArgs.Empty);
            OpenLinearConnection();
        };
        IssueSheet.LeaveConfirmed += (_, _) => CloseSheet();
        Linear.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(LinearWorkViewModel.NewCount), StringComparison.Ordinal))
            {
                Changed(nameof(LinearNewLine), nameof(HasLinearNewLine), nameof(LinearNewCached), nameof(CanRetryLinearNew), nameof(LinearNewName));   // the strip raises its names together, after StripFailed is set
                Reattend();   // the tray's tooltip carries the count
            }
        };
    }

    /// <summary>The sheet's close button and Back: unsaved edits on an open issue sheet ask before they go.</summary>
    /// <returns>True when the question is showing and the sheet stays open.</returns>
    internal bool AskBeforeClosingIssue() => IsIssueSheet && IsSheetOpen && IssueSheet.Leaving();

    private void OpenIssue(string key) => Navigate(new DeepLink(DeepLinkKind.Issue, key));

    // A link that would replace or close the open issue sheet while it has unsaved edits asks first; Discard follows the link.
    private bool AskBeforeLeavingFor(DeepLink link, bool rowSheet) =>
        IsIssueSheet && IsSheetOpen && IssueSheet.HasUnsaved
        && !(link.Kind == DeepLinkKind.Issue && string.Equals(link.Subject, IssueSheet.Key, StringComparison.Ordinal))
        && !(PageOnly(link.Kind) is not null && link.Kind != DeepLinkKind.ProjectAdd)
        && IssueSheet.Leaving(then: () => Navigate(link, rowSheet));

    // The issue part of opening the sheet (OnSheetOpened): the sheet names its issue at once and reads it.
    private void OnIssueSheetOpened(DeepLink link)
    {
        Changed(nameof(IsIssueSheet));
        if (link.Kind != DeepLinkKind.Issue || link.Subject is not { } key)
        {
            return;
        }

        IssueSheet.Show(key);
        if (Health.ApiUrl() is { } url)
        {
            _ = IssueSheet.Open(url, key, CancellationToken.None);
        }
    }
}
