using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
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
    public bool IsReviewPageShown => IsPageVisible && ReviewPageOpen && IsReviews;

    private bool ReviewPageOpen { get; set; }

    // A review link opens one PR's page over the Reviews list, not a sheet.
    private void OpenReviewPage(string repo, int number)
    {
        if (IsSheetOpen || (_sheetOpened && _sheetPage == PageId.Reviews))
        {
            if (KeepsTypedSheet())
            {
                return;
            }

            CloseSheet();   // one waiting over Reviews would come back over this PR
        }

        ReviewCameFrom(from: null);
        (_linkedReview, _linkedReviewConnection) = ((repo, number), Health.ConnectionEpoch);   // before GoTo, so coming to the tab reads nothing
        GoTo(PageId.Reviews);
        ReviewPageOpen = true;
        Changed(nameof(IsReviewPageShown), nameof(IsPagesShown));
        ReviewPage.FocusOnOpen();   // why: the list row the press came from hides now; the keys must reach the page
        var url = Health.ApiUrl();
        if (url is null || State is ShellState.NotRunning or ShellState.Unreadable)
        {
            _linkedReviewConnection = null;   // why: no address to read yet, or nothing answers there: the next round that can reads it
        }

        if (url is not null)
        {
            _ = ReviewPage.Open(url, repo, number, CancellationToken.None);
        }
    }

    // The linked pull request and the connection it was asked on (null: asked while Sindri was down or unreadable), so it is read again once Sindri is back.
    private (string Repo, int Number) _linkedReview;
    private int? _linkedReviewConnection;

    private Task ReadLinkedReview(Uri url, CancellationToken cancellationToken)
    {
        // Only while the page is shown: a read marks the newest commit as seen.
        if (!ReviewPageOpen || !IsReviews || State is ShellState.NotRunning or ShellState.Unreadable || _linkedReviewConnection == Health.ConnectionEpoch)
        {
            return Task.CompletedTask;
        }

        _linkedReviewConnection = Health.ConnectionEpoch;
        return ReviewPage.Open(url, _linkedReview.Repo, _linkedReview.Number, cancellationToken);
    }

    // Leaving Reviews, for Settings too, ends the reads and the watch; coming back to an open review page asks whether its review still runs.
    private void TurnReviewPage(PageId to)
    {
        if (IsReviews)
        {
            ReviewPage.Cancel();
        }
        else if (to == PageId.Reviews && ReviewPageOpen)
        {
            ReviewPage.Return();
        }
    }

    /// <summary>Closes the review page; the Reviews list shows again.</summary>
    internal void CloseReviewPage()
    {
        ReviewPage.Cancel();
        ReviewCameFrom(from: null);
        ReviewPageOpen = false;
        if (ReviewPage.ShowsNext)
        {
            Reviews.ShowPlace(ReviewPage.Trail, ReviewPage.Shown.Repo, ReviewPage.Shown.Number);
        }

        ReviewPage.Trail = [];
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
            // why: every finding shares one link, so OpenSheet takes a second ask for the same sheet and would not ask
            if (!KeepsTypedSheet() && OpenSheet(DeepLink.FixTaskSheet) && Health.ApiUrl() is { } url)
            {
                ReviewFix.Open(url, e);
            }
        };
        ReviewFix.Closed += (_, e) =>
        {
            if (_sheetOpened && IsFixTaskSheet)
            {
                CloseSheet();
            }

            ReviewPage.ReturnFromFix(e.Focus);
        };
    }

    private void OnFixSheetOpened() => Changed(nameof(IsFixTaskSheet), nameof(SheetTitleIsMono));

    /// <summary>Opens Reviews from Home's waiting line.</summary>
    internal void OpenReviews() => GoTo(PageId.Reviews);

    // A press on a row remembers the list's order, which "Next pull request" walks (issue 2980).
    private void InitReviewNext()
    {
        Reviews.OpenRequested += (_, e) =>
        {
            ReviewPage.Trail = Reviews.QueueOrder();
            Navigate(e.Link);
        };
        ReviewPage.NextRequested += (_, e) => Navigate(DeepLink.ForReview(e.Repo, e.Number));
    }

    [MemberNotNull(nameof(Reviews), nameof(ReviewPage), nameof(ReviewFix))]
    private void InitReviews(WindowPorts ports)
    {
        Reviews = new ReviewsPageViewModel(_api, _clock, _store);
        ReviewPage = new ReviewPageViewModel(_api, memory: null, _store, ports.Terminal, _clock);
        ReviewPage.Opened += (_, e) => _ = Reviews.MarkSeen(e.Repo, e.Number, e.HeadSha);
        ReviewFix = new ReviewFixSheetViewModel(_api, _clock);
        Reviews.LibraryRequested += (_, _) =>
        {
            if (OpenSheet(DeepLink.LibrarySheet))
            {
                OpenerLibrary = true;
            }
        };
        InitReviewFix();
        ReviewPage.BackRequested += (_, _) => LeaveReviewPage();
        InitReviewNext();
        Reviews.ConnectRequested += (_, e) => Navigate(e.Link);
        Reviews.ConnectionsRequested += (_, _) => GoTo(PageId.Connections);
        FollowReviews();
        PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(IsReviews), StringComparison.Ordinal))
            {
                Reviews.SetShown(IsReviews);
                if (Health.ApiUrl() is { } url)
                {
                    _ = ReadLinkedReview(url, CancellationToken.None);
                }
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

    private bool _reviewsInitialized;
    private long _reviewsSeen;
    private DateTimeOffset _reviewsLastRead = DateTimeOffset.MinValue;
    private Uri? _reviewsUrl;
    private int _reviewsConnection = -1;

    private void FollowReviews()
    {
        Health.Follow(RefreshReviews);
        Health.Follow(ReadLinkedReview);
    }

    private async Task RefreshReviews(Uri url, CancellationToken cancellationToken)
    {
        var connection = Health.ConnectionEpoch;
        if (!url.Equals(_reviewsUrl) || connection != _reviewsConnection)
        {
            _reviewsInitialized = false;
            Reviews.SetUrl(url);
        }

        var heard = Health.ReviewEvents;
        var moved = heard != _reviewsSeen;
        if (!IsReviewsDue(moved))
        {
            return;
        }

        if (await Health.InTurn(() => Reviews.TryRefresh(url, cancellationToken), IsReviews).ConfigureAwait(true))
        {
            _reviewsInitialized = true;
            _reviewsSeen = heard;
            _reviewsLastRead = _clock.GetUtcNow();
            _reviewsUrl = url;
            _reviewsConnection = connection;
        }
    }

    private bool IsReviewsDue(bool moved) =>
        !_reviewsInitialized || IsReviews || moved || _clock.GetUtcNow() - _reviewsLastRead >= _reviewsBackgroundEvery;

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
