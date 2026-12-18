using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): Ph4b Clawban UI parity controls, sidebar, stats strip, card actions, and Card Detail Panel.</summary>
internal static partial class Labels
{
    /// <summary>Sidebar Boards section title.</summary>
    internal const string BoardSidebarBoards = "BOARDS";

    /// <summary>Sidebar Live Agents section title.</summary>
    internal const string BoardSidebarAgents = "LIVE AGENTS (REX)";

    /// <summary>Sidebar empty live agents message.</summary>
    internal const string BoardNoLiveAgents = "No live sessions on this board.";

    /// <summary>Sidebar button to add a new board.</summary>
    internal const string BoardAddBoard = "+ Add board";

    /// <summary>Placeholder for a new board's name.</summary>
    internal const string BoardNewNamePrompt = "Board name";

    /// <summary>Placeholder for a new board's repo.</summary>
    internal const string BoardNewRepoPrompt = "owner/repo (optional)";

    /// <summary>Create button for the inline new-board form.</summary>
    internal const string BoardCreateButton = "Create";

    /// <summary>Accessible name for the Linear project picker in "+ Add board".</summary>
    internal const string BoardNewProjectPrompt = "Linear project (optional)";

    /// <summary>Manual board option in the Linear project picker.</summary>
    internal const string BoardProjectNone = "None (manual board)";

    /// <summary>Header button to pull Linear issues onto a project-backed board.</summary>
    internal const string BoardSyncLinear = "Sync Linear";

    /// <summary>Header button label while syncing Linear issues.</summary>
    internal const string BoardSyncingLinear = "Syncing…";

    /// <summary>Header pill prefix for a Linear project-backed board.</summary>
    internal static string BoardProjectPill(string project) => "Linear · " + project;

    /// <summary>Status line after a successful Linear project sync: "Synced 4 issues from Checkout rewrite".</summary>
    internal static string BoardSyncedLinear(int total, string project) =>
        $"Synced {Count(total, "issue", "issues")} from {project}";

    /// <summary>Filter search box placeholder.</summary>
    internal const string BoardFilterPrompt = "Filter";

    /// <summary>Filter search box accessible name.</summary>
    internal const string BoardFilterName = "Filter board cards";

    /// <summary>Auto-move indicator chip in the stats strip.</summary>
    internal const string BoardAutoMove = "auto-move";

    /// <summary>Column bottom quick-add button.</summary>
    internal const string BoardAddCard = "+ Add card";

    /// <summary>Quick-add card title placeholder.</summary>
    internal const string BoardAddCardPrompt = "Card title…";

    /// <summary>Column collapse button tooltip.</summary>
    internal const string BoardCollapseColumn = "Collapse column";

    /// <summary>Column expand button tooltip.</summary>
    internal const string BoardExpandColumn = "Expand column";

    /// <summary>Card Start action button label.</summary>
    internal const string BoardStartCard = "▶ Start";

    /// <summary>Card Start action accessible name.</summary>
    internal const string BoardStartCardName = "Start";

    /// <summary>Card Review button label for one PR.</summary>
    internal const string BoardReviewPr = "Review";

    /// <summary>Card Peek terminal preview button label.</summary>
    internal const string BoardPeek = ">_ Peek";

    /// <summary>Card Peek accessible name.</summary>
    internal const string BoardPeekName = "Peek terminal";

    /// <summary>Card Move-to menu button label.</summary>
    internal const string BoardMoveTo = "Move";

    /// <summary>Card Move-to accessible name.</summary>
    internal const string BoardMoveToName = "Move card to column";

    /// <summary>Detail panel close button accessible name.</summary>
    internal const string BoardDetailClose = "Close card details";

    /// <summary>Detail panel Status field label.</summary>
    internal const string BoardDetailStatus = "Status";

    /// <summary>Detail panel Priority field label.</summary>
    internal const string BoardDetailPriority = "Priority";

    /// <summary>Detail panel Due field label.</summary>
    internal const string BoardDetailDue = "Due";

    /// <summary>Detail panel Due placeholder.</summary>
    internal const string BoardDetailDuePrompt = "Add due date";

    /// <summary>Detail panel Labels field label.</summary>
    internal const string BoardDetailLabels = "Labels";

    /// <summary>Detail panel Labels placeholder.</summary>
    internal const string BoardDetailLabelsPrompt = "feature, bug…";

    /// <summary>Detail panel Hands-off toggle label.</summary>
    internal const string BoardDetailHandsOffTitle = "Hands-off — I'll handle this one";

    /// <summary>Detail panel Hands-off explanation.</summary>
    internal const string BoardDetailHandsOffHelp = "Sindri automation won't start runs or move this card while Hands-off is on.";

    /// <summary>Detail panel Notes section title.</summary>
    internal const string BoardDetailNotes = "NOTES";

    /// <summary>Detail panel Notes placeholder.</summary>
    internal const string BoardDetailNotesPrompt = "Add notes…";

    /// <summary>Detail panel Agent section title.</summary>
    internal const string BoardDetailAgent = "AGENT · REX";

    /// <summary>Detail panel Branch row label.</summary>
    internal const string BoardDetailBranch = "Branch";

    /// <summary>Detail panel Open link button.</summary>
    internal const string BoardDetailOpen = "Open";

    /// <summary>Inline Peek header close button.</summary>
    internal const string BoardPeekClose = "Close";

    /// <summary>Stats strip running count: "Running 2".</summary>
    internal static string BoardRunning(int count) => string.Create(CultureInfo.InvariantCulture, $"Running {count}");

    /// <summary>Stats strip needs-you count: "Needs you: 1".</summary>
    internal static string BoardNeedsYou(int count) => string.Create(CultureInfo.InvariantCulture, $"Needs you: {count}");

    /// <summary>Stats strip open count: "10 open".</summary>
    internal static string BoardOpenCount(int count) => string.Create(CultureInfo.InvariantCulture, $"{count} open");

    /// <summary>Stats strip PR count: "6 PRs open · 1 failing" or "2 PRs open".</summary>
    internal static string BoardPrSummary(int open, int failing) =>
        failing > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{open} {(open == 1 ? "PR" : "PRs")} open · {failing} failing")
            : string.Create(CultureInfo.InvariantCulture, $"{open} {(open == 1 ? "PR" : "PRs")} open");

    /// <summary>Card Review button label: "Review" for 1 PR, "Review 2" for multiple.</summary>
    internal static string BoardReviewCount(int count) =>
        count > 1 ? string.Create(CultureInfo.InvariantCulture, $"{BoardReviewPr} {count}") : BoardReviewPr;

    /// <summary>Detail panel pull requests heading: "Pull requests (1)".</summary>
    internal static string BoardPullRequestsHead(int count) => string.Create(CultureInfo.InvariantCulture, $"Pull requests ({count})");

    /// <summary>Board mutation failure note.</summary>
    internal static string BoardActionFailed(string action, Error error) => $"Couldn't {action}. " + InstanceRefused(error);
}
