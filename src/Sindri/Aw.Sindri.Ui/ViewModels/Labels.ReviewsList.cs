using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Reviews tab and its list (review page spec §6.1, §16).</summary>
internal static partial class Labels
{
    /// <summary>The ninth tab's label.</summary>
    internal const string ReviewsTab = "Reviews";

    /// <summary>The page's name.</summary>
    internal const string ReviewsPageTitle = "Reviews";

    /// <summary>The page before its first answer.</summary>
    internal const string ReadingReviews = "Reading your PRs…";

    /// <summary>The word beside a project section's name.</summary>
    internal const string ReviewsProjectKind = "project";

    /// <summary>A draft PR's chip.</summary>
    internal const string ReviewsDraft = "draft";

    /// <summary>A PR the owner opened.</summary>
    internal const string ReviewsYou = "you";

    /// <summary>CI passed.</summary>
    internal const string ReviewsCiPassing = "passing";

    /// <summary>CI failed.</summary>
    internal const string ReviewsCiFailing = "failing";

    /// <summary>CI is running.</summary>
    internal const string ReviewsCiRunning = "running";

    /// <summary>No CI ran.</summary>
    internal const string ReviewsCiNone = "no CI";

    /// <summary>CI on the PR's newest commit hasn't been read yet.</summary>
    internal const string ReviewsCiUnread = "not read";

    /// <summary>The PR names a design doc.</summary>
    internal const string ReviewsClaimsDoc = "claims a doc";

    /// <summary>The PR names no design doc.</summary>
    internal const string ReviewsNoDoc = "no doc named";

    /// <summary>The login prompt's Save button.</summary>
    internal const string ReviewsLoginSave = "Save";

    /// <summary>The login field's name.</summary>
    internal const string ReviewsLoginFieldName = "GitHub login";

    /// <summary>The line over the Connect GitHub action: what the page shows.</summary>
    internal const string ReviewsConnectLine = "Pull requests waiting on your review, with their threads and checks.";

    /// <summary>The hint line under the list.</summary>
    internal const string ReviewsHint = "J K next / previous PR · Enter open · G V go to Reviews";

    /// <summary>The first column's heading.</summary>
    internal const string ReviewsColPr = "PULL REQUEST";

    /// <summary>The author column's heading.</summary>
    internal const string ReviewsColAuthor = "AUTHOR";

    /// <summary>The age column's heading.</summary>
    internal const string ReviewsColAge = "AGE";

    /// <summary>The CI column's heading.</summary>
    internal const string ReviewsColCi = "CI";

    /// <summary>The review decision column's heading.</summary>
    internal const string ReviewsColReview = "REVIEW";

    /// <summary>The comment count column's heading.</summary>
    internal const string ReviewsColComments = "COMMENTS";

    /// <summary>The sidebar's heading.</summary>
    internal const string ReviewsSidebarHeading = "PR REVIEW";

    /// <summary>The sidebar's screen-reader name.</summary>
    internal const string ReviewsSidebarName = "PR Review";

    /// <summary>The tooltip of a hidden repo's button.</summary>
    internal const string ReviewsShowRepoTip = "Show this repo again";

    /// <summary>The sidebar entry for PRs that ask for the owner's review.</summary>
    internal const string ReviewsBoardNeeds = "Needs My Review";

    /// <summary>The sidebar entry for the owner's own open PRs.</summary>
    internal const string ReviewsBoardMine = "My PRs";

    /// <summary>The queue of Needs My Review when nothing asks for the owner's review but the other entry has PRs.</summary>
    internal const string ReviewsBoardNeedsEmpty = "Nothing asks for your review right now.";

    /// <summary>The queue of My PRs when the owner has none open but the other entry has PRs.</summary>
    internal const string ReviewsBoardMineEmpty = "You have no open PRs right now.";

    /// <summary>The reviewers' verdicts add up to an approval.</summary>
    internal const string ReviewsDecisionApproved = "approved";

    /// <summary>A reviewer asks for changes.</summary>
    internal const string ReviewsDecisionChanges = "changes requested";

    /// <summary>The repo menu: put the repo first.</summary>
    internal const string ReviewsMenuTop = "Move to Top";

    /// <summary>The repo menu: move the repo up one place.</summary>
    internal const string ReviewsMenuUp = "Move Up";

    /// <summary>The repo menu: move the repo down one place.</summary>
    internal const string ReviewsMenuDown = "Move Down";

    /// <summary>The repo menu: forget the viewer's order.</summary>
    internal const string ReviewsMenuReset = "Reset Repo Order to A to Z";

    /// <summary>The repo menu: hide the repo from the queue.</summary>
    internal const string ReviewsMenuHide = "Hide Repo";

    /// <summary>The button that shows a hidden repo again: the repo follows.</summary>
    internal static string ReviewsShowRepo(string repo) => "Show " + repo;

    /// <summary>The footer's count of hidden repos: "2 hidden repos".</summary>
    internal static string ReviewsHiddenRepos(int count) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} hidden {(count == 1 ? "repo" : "repos")}");

    /// <summary>A sidebar entry's screen-reader name: "Needs My Review, 3 PRs, shown".</summary>
    internal static string ReviewsBoardName(string title, int count, bool selected) =>
        string.Create(CultureInfo.InvariantCulture, $"{title}, {count} {(count == 1 ? "PR" : "PRs")}{(selected ? ", shown" : string.Empty)}");

    /// <summary>A repo heading's screen-reader name: "acme/api, 3 PRs, open".</summary>
    internal static string ReviewsRepoName(string repo, int count, bool folded) =>
        string.Create(CultureInfo.InvariantCulture, $"{repo}, {count} {(count == 1 ? "PR" : "PRs")}, {(folded ? "folded" : "open")}");

    /// <summary>A row's labels as one phrase for the screen reader: "labels bug, api".</summary>
    internal static string ReviewsLabelsName(IReadOnlyList<string> names) => "labels " + string.Join(", ", names);

    /// <summary>A row's comment count as one phrase: "3 comments".</summary>
    internal static string ReviewsCommentsName(int count) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? "comment" : "comments")}");

    /// <summary>A row's tooltip: the two facts it has no column for.</summary>
    internal static string ReviewsDetailTip(string required, string doc) => $"Required checks: {required} · {doc}";

    /// <summary>The library errors sheet's title.</summary>
    internal const string LibrarySheetTitle = "Library errors";

    /// <summary>The sheet's first section: docs stored with errors.</summary>
    internal const string LibraryBrokenTitle = "Docs with errors";

    /// <summary>The sheet's second section: files that almost read as docs.</summary>
    internal const string LibraryNearMissTitle = "Near misses";

    /// <summary>The sheet's third section: folders that couldn't be read.</summary>
    internal const string LibraryRootsTitle = "Folders that can't be read";

    /// <summary>The sheet when the library has nothing to fix.</summary>
    internal const string LibraryClean = "Nothing to fix.";

    /// <summary>The library sheet when its read failed: the reason follows.</summary>
    internal static string LibraryFailed(Error error) => "Couldn't read the library just now. " + InstanceRefused(error);

    /// <summary>The sheet's counts: "41 docs, 3 with errors", "33 docs, 1 folder can't be read".</summary>
    internal static string LibrarySummary(int docs, int withErrors, int unreadableRoots)
    {
        var parts = new List<string> { string.Create(CultureInfo.InvariantCulture, $"{docs} {(docs == 1 ? "doc" : "docs")}") };
        if (withErrors > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{withErrors} with errors"));
        }

        if (unreadableRoots > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{unreadableRoots} {(unreadableRoots == 1 ? "folder" : "folders")} can't be read"));
        }

        return string.Join(", ", parts);
    }

    /// <summary>The sheet while its read is out.</summary>
    internal const string ReadingLibrary = "Reading the library…";

    /// <summary>The sheet's close button.</summary>
    internal const string LibraryClose = "Close";

    /// <summary>The header's source part: "GitHub synced 14 min ago".</summary>
    internal static string ReviewsSource(string text) => "GitHub " + text;

    /// <summary>The header's login part.</summary>
    internal static string ReviewsAs(string login) => "reviews as " + login;

    /// <summary>The header's count part: "4 open PRs in 2 repos".</summary>
    internal static string ReviewsOpenIn(int prs, int repos) =>
        string.Create(CultureInfo.InvariantCulture, $"{prs} open {(prs == 1 ? "PR" : "PRs")} in {repos} {(repos == 1 ? "repo" : "repos")}");

    /// <summary>The tab's screen-reader name once PRs wait: "Reviews, 2 waiting on you".</summary>
    internal static string ReviewsBadgeName(string label, string count) => $"{label}, {count} waiting on you";

    /// <summary>Home's line: "2 PRs waiting on you".</summary>
    internal static string ReviewsWaitingLine(int count) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? "PR" : "PRs")} waiting on you");

    /// <summary>An age, floored: "12 min", "5 h", "2 d". A PR's on the Reviews list and a status line's on a board card.</summary>
    internal static string ReviewsAge(TimeSpan age) =>
        age.TotalHours < 1 ? string.Create(CultureInfo.InvariantCulture, $"{Math.Max(0, (int)age.TotalMinutes)} min")
        : age.TotalDays < 1 ? string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalHours} h")
        : string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalDays} d");

    /// <summary>The page when a read failed: the reason follows.</summary>
    internal static string ReviewsFailed(Error error) =>
        "Couldn't read your PRs just now. " + (SindriApiReads.IsNotAnswering(error) ? "Sindri isn't answering. Try again in a moment." : Capitalised(error.Message));

    /// <summary>The Required column of a row whose project names no checks.</summary>
    internal const string ReviewsRequiredNone = "No required checks";

    /// <summary>The Required column of a row whose checks aren't read yet.</summary>
    internal const string ReviewsRequiredUnread = "—";

    /// <summary>What the Reviews page is for, over a login prompt.</summary>
    internal const string ReviewsLoginPageLine = "Your open PRs and the ones waiting on your review.";

    /// <summary>The Reconnect button.</summary>
    internal const string ReviewsReconnect = "Reconnect GitHub";

    /// <summary>An empty cache before a successful refresh.</summary>
    internal const string ReviewsUnverified = "We couldn't verify the current PR list.";

    /// <summary>Rows kept after a request failed.</summary>
    internal const string ReviewsCachedRows = "These PRs may be stale.";

    /// <summary>The last read and its effect on the visible rows.</summary>
    internal static string ReviewsStaleRows(string warning) => $"{warning} {ReviewsCachedRows}";

    /// <summary>The Retry button.</summary>
    internal const string ReviewsRetry = "Retry";

    /// <summary>The Retry button while a retry read is in flight.</summary>
    internal const string ReviewsRetrying = "Retrying…";

    /// <summary>The line under Retry when an unreachable login prompt still gets no answer.</summary>
    internal static string ReviewsLoginRetryFailed(string time) => $"Still no answer, tried at {time}";

    /// <summary>The words over the typed login box when a fix is offered first.</summary>
    internal const string ReviewsLoginOrType = "Or type your GitHub login";

    /// <summary>The words over the typed login box when it is the only way.</summary>
    internal const string ReviewsLoginType = "Type your GitHub login";

    /// <summary>The typed login box's placeholder.</summary>
    internal const string ReviewsLoginPlaceholder = "octocat";

    /// <summary>The connection gave no login and nothing says why.</summary>
    internal static string ReviewsLoginUnread(string connection) => $"Sindri couldn't read your login from GitHub ({connection}).";

    /// <summary>The connection's token is refused or gone.</summary>
    internal static string ReviewsLoginSignIn(string connection) => $"GitHub turned down Sindri's sign-in for {connection}.";

    /// <summary>GitHub did not answer.</summary>
    internal static string ReviewsLoginUnreachable(string connection) => $"GitHub didn't answer for {connection}.";

    /// <summary>The connection is a GitHub host Sindri doesn't read logins from.</summary>
    internal static string ReviewsLoginUnsupportedHost(string connection) => $"Sindri can't read your login from {connection}'s GitHub host.";
}
