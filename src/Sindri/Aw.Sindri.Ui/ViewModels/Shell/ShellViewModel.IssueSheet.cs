using System.Diagnostics.CodeAnalysis;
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

    /// <summary>Home's cached activity count; null when none are new. It opens Work on the Linear view.</summary>
    public string? LinearCachedChangesLine => Linear.NewCount > 0 ? Labels.LinearCachedChanges(Linear.NewCount) : null;

    /// <summary>True when Home draws the Linear line.</summary>
    public bool HasLinearCachedChangesLine => LinearCachedChangesLine is not null;

    /// <summary>Home's Linear line: Work, on the Linear view.</summary>
    internal void OpenLinear()
    {
        Board.Choose(board: false);
        Linear.Choose(linear: true);
        GoTo(PageId.Work);
    }

    [MemberNotNull(nameof(IssueSheet))]
    private void InitIssueSheet(ILauncher launcher)
    {
        IssueSheet = new LinearIssueSheetViewModel(_api, launcher, _clock);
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
                Changed(nameof(LinearCachedChangesLine), nameof(HasLinearCachedChangesLine));
                Reattend();   // the tray's tooltip carries the count
            }
        };
    }

    /// <summary>The sheet's close button and Back: unsaved edits on an open issue sheet ask before they go.</summary>
    /// <returns>True when the question is showing and the sheet stays open.</returns>
    internal bool AskBeforeClosingIssue() => IsIssueSheet && IsSheetOpen && IssueSheet.Leaving();

    private void OpenIssue(string key) => Navigate(new DeepLink(DeepLinkKind.Issue, key));

    // A link that would replace or close the open issue sheet while it has unsaved edits asks first; Discard follows the link.
    // A sheet waiting on another page is shown again first, so the question can be seen.
    private bool AskBeforeLeavingFor(DeepLink link, bool rowSheet)
    {
        if (!WouldDropIssueEdits(link)
            || (PageOnly(link.Kind) is not null && link.Kind != DeepLinkKind.ProjectAdd))
        {
            return false;
        }

        if (!IsSheetOpen)
        {
            GoTo(_sheetPage);
        }

        return IssueSheet.Leaving(then: () => Navigate(link, rowSheet));
    }

    private bool WouldDropIssueEdits(DeepLink link) =>
        IsIssueSheet && _sheetOpened && IssueSheet.HasUnsaved
        && !(link.Kind == DeepLinkKind.Issue && string.Equals(link.Subject, IssueSheet.Key, StringComparison.Ordinal));

    // The check every way of opening a sheet passes (OpenSheet): the issue is shown again and asked about, and Discard goes on where the click was.
    private bool AsksBeforeReplacing(DeepLink link, Action goOn)
    {
        if (!WouldDropIssueEdits(link))
        {
            return false;
        }

        var from = CurrentPage;
        if (!IsSheetOpen)
        {
            GoTo(_sheetPage);
        }

        return IssueSheet.Leaving(then: () =>
        {
            GoTo(from);
            goOn();
        });
    }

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
