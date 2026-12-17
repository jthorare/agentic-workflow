using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The Reviews tab in the shell (<see cref="ShellViewModel"/>, continued; review page spec §3, §6.1): the ninth tab, its waiting-count badge and Home's waiting line.</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The Reviews list.</summary>
    public ReviewsPageViewModel Reviews { get; private set; }

    /// <summary>One PR's review page, shown over the Reviews list while a 'reviews/&lt;owner&gt;/&lt;repo&gt;/&lt;number&gt;' link is open (review page spec §6.2).</summary>
    public ReviewPageViewModel ReviewPage { get; private set; }

    /// <summary>The fix-task sheet's content.</summary>
    public ReviewFixSheetViewModel ReviewFix { get; private set; }

    /// <summary>True when the sheet is the fix-task sheet.</summary>
    public bool IsFixTaskSheet => SheetLink?.Kind == DeepLinkKind.FixTaskSheet;

    /// <summary>True while the review page shows over the Reviews list.</summary>
    public bool IsReviewPageShown => ReviewPageOpen && IsReviews;

    private bool ReviewPageOpen { get; set; }

    // A review link opens one PR's page over the Reviews list, not a sheet.
    private void OpenReviewPage(string repo, int number)
    {
        if (IsSheetOpen)
        {
            CloseSheet();
        }

        GoTo(PageId.Reviews);
        ReviewPageOpen = true;
        Changed(nameof(IsReviewPageShown), nameof(IsPagesShown));
        if (Health.ApiUrl() is { } url)
        {
            _ = ReviewPage.Open(url, repo, number, CancellationToken.None);
        }
    }

    /// <summary>Closes the review page; the Reviews list shows again.</summary>
    internal void CloseReviewPage()
    {
        ReviewPageOpen = false;
        Changed(nameof(IsReviewPageShown), nameof(IsPagesShown));
    }

    /// <summary>True on Reviews.</summary>
    public bool IsReviews => CurrentPage == PageId.Reviews;

    /// <summary>Home's line under the Needs-you rows ("2 PRs waiting on you"); null when none wait. It opens Reviews.</summary>
    public string? ReviewsWaitingLine { get; private set; }

    /// <summary>True when the sheet is the library errors sheet.</summary>
    public bool IsLibrarySheet => SheetLink?.Kind == DeepLinkKind.LibrarySheet;

    /// <summary>True when the Reviews header's library button opened the sheet, so Esc and Close return focus to it.</summary>
    internal bool OpenerLibrary { get; private set; }

    private void OnLibrarySheetOpened()
    {
        OpenerLibrary = false;   // the sheet's own opening clears it; the button's handler sets it right after
        Changed(nameof(IsLibrarySheet), nameof(SheetTitleIsMono));
    }

    private void InitReviewFix()
    {
        ReviewPage.FixRequested += (_, e) =>
        {
            OpenSheet(DeepLink.FixTaskSheet);
            if (Health.ApiUrl() is { } url)
            {
                ReviewFix.Open(url, e);
            }
        };
        ReviewFix.Closed += (_, e) =>
        {
            if (IsSheetOpen)
            {
                CloseSheet();
            }

            ReviewPage.ReturnFromFix(e.Focus);
        };
    }

    private void OnFixSheetOpened() => Changed(nameof(IsFixTaskSheet), nameof(SheetTitleIsMono));

    /// <summary>Opens Reviews from Home's waiting line.</summary>
    internal void OpenReviews() => GoTo(PageId.Reviews);

    [MemberNotNull(nameof(Reviews), nameof(ReviewPage), nameof(ReviewFix))]
    private void InitReviews()
    {
        Reviews = new ReviewsPageViewModel(_api, _clock);
        ReviewPage = new ReviewPageViewModel(_api);
        ReviewFix = new ReviewFixSheetViewModel(_api, _clock);
        Reviews.LibraryRequested += (_, _) =>
        {
            OpenSheet(DeepLink.LibrarySheet);
            OpenerLibrary = true;
        };
        InitReviewFix();
        ReviewPage.BackRequested += (_, _) => CloseReviewPage();
        Reviews.OpenRequested += (_, e) => Navigate(e.Link);
        Reviews.ConnectRequested += (_, e) => Navigate(e.Link);
        Reviews.ConnectionsRequested += (_, _) => GoTo(PageId.Connections);
        FollowReviews();
        PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(IsReviews), StringComparison.Ordinal))
            {
                Reviews.SetShown(IsReviews);
            }
        };
        Reviews.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(ReviewsPageViewModel.WaitingCount), StringComparison.Ordinal))
            {
                ShowWaiting(Reviews.WaitingCount);
            }
        };
    }

    // Background badge refresh cap (#2775): when Reviews is not the open tab and no review/connection/profile/repo event
    // arrived, wait at least 60 s between background reads so service.ran and fleet.changed bursts don't storm GET /sindri/reviews.
    private static readonly TimeSpan _reviewsBackgroundEvery = TimeSpan.FromSeconds(60);

    private void FollowReviews()
    {
        var initialized = false;
        var seen = 0L;
        var lastRead = DateTimeOffset.MinValue;
        Health.Follow((url, token) =>
        {
            var heard = Health.ReviewEvents;
            var moved = heard != seen;
            var now = _clock.GetUtcNow();
            var due = !initialized || IsReviews || moved || now - lastRead >= _reviewsBackgroundEvery;
            if (!due)
            {
                return Task.CompletedTask;
            }

            initialized = true;
            seen = heard;
            lastRead = now;
            return Reviews.Refresh(url, token);
        });
    }

    // The tab's badge and Home's line follow the waiting count: empty and gone at 0.
    private void ShowWaiting(int count)
    {
        ShowPageCount(PageId.Reviews, count > 0 ? count.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty);
        ReviewsWaitingLine = count > 0 ? Labels.ReviewsWaitingLine(count) : null;
        Changed(nameof(ReviewsWaitingLine), nameof(HasReviewsWaitingLine));
    }

    /// <summary>True when Home draws the waiting line.</summary>
    public bool HasReviewsWaitingLine => ReviewsWaitingLine is not null;
}
