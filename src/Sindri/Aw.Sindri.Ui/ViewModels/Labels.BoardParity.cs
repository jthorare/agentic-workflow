using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): Ph4b Clawban UI parity controls, sidebar, stats strip, card actions, and Card Detail Panel.</summary>
internal static partial class Labels
{
    /// <summary>Sidebar Boards section title.</summary>
    internal const string BoardSidebarBoards = "BOARDS";

    /// <summary>Sidebar Live Agents section title.</summary>
    internal const string BoardSidebarAgents = "LIVE AGENTS";

    /// <summary>Sidebar empty live agents message.</summary>
    internal const string BoardNoLiveAgents = "No live sessions on this board.";

    /// <summary>What a screen reader hears after the row of the card the panel shows.</summary>
    internal const string BoardAgentOpen = "open";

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
    internal const string BoardAssignedToMe = "Assigned to me";

    internal const string BoardFollowAssignments = "Follow my Linear assignments";

    internal const string BoardFollowAssignmentsHelp = "Shows only your open Linear issues, from every project. Cards not assigned to you are kept under Saved cards. Sindri doesn't change anything in Linear.";

    internal const string BoardSavedCards = "Saved cards";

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

    /// <summary>Board strip Workflows/Settings toggle button label.</summary>
    internal const string BoardWorkflowsButton = "Workflows";

    /// <summary>Board strip Workflows/Settings toggle button accessible name.</summary>
    internal const string BoardWorkflowsButtonName = "Board workflows and settings";

    /// <summary>Board settings panel heading.</summary>
    internal const string BoardSettingsTitle = "Board settings";

    /// <summary>Board settings close button accessible name.</summary>
    internal const string BoardSettingsClose = "Close board settings";

    /// <summary>Board settings Auto-move switch title.</summary>
    internal const string BoardSettingsAutoMoveTitle = "Auto-move";

    /// <summary>Chip on a board whose bindings form a circle.</summary>
    internal const string BoardCircles = "workflows go in a circle";

    /// <summary>Board settings Auto-move explanation.</summary>
    internal const string BoardSettingsAutoMoveHelp = "Auto-move cards when a bound workflow succeeds.";

    /// <summary>Board settings Add Stage Workflow heading.</summary>
    internal const string BoardSettingsAddTitle = "ADD STAGE WORKFLOW";

    /// <summary>Board settings Stage/Column field label.</summary>
    internal const string BoardSettingsColumnLabel = "Stage";

    /// <summary>Board settings Trigger field label.</summary>
    internal const string BoardSettingsTriggerLabel = "Trigger";

    /// <summary>Board settings Workflow field label.</summary>
    internal const string BoardSettingsWorkflowLabel = "Workflow";

    /// <summary>Board settings Workflow slug input placeholder.</summary>
    internal const string BoardSettingsWorkflowPrompt = "Workflow slug (e.g. bug-to-pr)";

    /// <summary>Board settings Workflow picker accessible name.</summary>
    internal const string BoardSettingsWorkflowPickerName = "Pick a workflow";

    /// <summary>Board settings Move-to-column field label.</summary>
    internal const string BoardSettingsOutcomeLabel = "On success";

    /// <summary>Board settings optional empty destination choice.</summary>
    internal const string BoardSettingsNoOutcome = "(Keep column)";

    /// <summary>Board settings Add/Save binding button text.</summary>
    internal const string BoardSettingsSaveBinding = "Save binding";

    /// <summary>Board settings existing bindings section heading.</summary>
    internal const string BoardSettingsBindingsTitle = "STAGE WORKFLOWS";

    /// <summary>Board settings empty bindings state.</summary>
    internal const string BoardSettingsNoBindings = "No stage workflows configured yet.";

    /// <summary>Board settings archive section heading.</summary>
    internal const string BoardSettingsArchiveTitle = "ARCHIVE BOARD";

    /// <summary>Board settings archive explanation.</summary>
    internal const string BoardSettingsArchiveHelp = "Hides this board and stops its stage workflows and Linear sync. History stays in the ledger.";

    /// <summary>Board settings initial archive button label.</summary>
    internal const string BoardSettingsArchiveButton = "Archive board";

    /// <summary>Board settings archive confirmation button label.</summary>
    internal const string BoardSettingsArchiveConfirm = "Confirm archive";

    /// <summary>Board settings archive cancel button label.</summary>
    internal const string BoardSettingsArchiveCancel = "Cancel";

    /// <summary>Trigger label for enter event.</summary>
    internal const string BoardTriggerEnter = "On enter";

    /// <summary>Trigger label for exit event.</summary>
    internal const string BoardTriggerExit = "On exit";

    /// <summary>Binding active badge text.</summary>
    internal const string BoardBindingActive = "Active";

    /// <summary>Binding paused badge text.</summary>
    internal const string BoardBindingPaused = "Paused";

    /// <summary>Binding pause action text.</summary>
    internal const string BoardBindingPause = "Pause";

    /// <summary>Binding resume action text.</summary>
    internal const string BoardBindingResume = "Resume";

    /// <summary>Binding remove action text.</summary>
    internal const string BoardBindingRemove = "Remove";

    /// <summary>Column bottom quick-add button.</summary>
    internal const string BoardAddCard = "+ Add card";

    /// <summary>Quick-add card title placeholder.</summary>
    internal const string BoardAddCardPrompt = "Title, issue key or link…";

    /// <summary>The button that adds a card and starts its agent.</summary>
    internal const string BoardAddAndStart = "Add and start";

    /// <summary>The tooltip of "Add and start" without its list of agents: which agent it starts, and how to get another one.</summary>
    internal const string BoardAddAndStartTip = "Starts Claude Code. For another agent, add the card, open it, pick the agent, then press Start.";

    /// <summary>The tooltip of "Add and start" beside its list of agents.</summary>
    internal const string BoardAddAndStartListTip = "Adds the card and starts the agent shown beside this button.";

    /// <summary>Why a long message adds no card.</summary>
    internal const string BoardAddCardTooLong = "That message is over 8,000 characters. Shorten it, then add it.";

    /// <summary>Column collapse button tooltip.</summary>
    internal const string BoardCollapseColumn = "Collapse column";

    /// <summary>Column expand button tooltip.</summary>
    internal const string BoardExpandColumn = "Expand column";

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

    /// <summary>Card quick action chevron menu accessible name.</summary>
    internal const string BoardQuickActionMenuName = "More quick actions";
    internal const string BoardQuickActionMore = "More";

    internal const string BoardResumeRefusedOpen = "Open the card to see what to do.";

    /// <summary>Card quick action chevron menu tooltip.</summary>
    internal const string BoardQuickActionMenuTip = "Quick actions for this card";

    /// <summary>Card quick action button text while running.</summary>
    internal const string BoardQuickActionRunning = "Running…";

    /// <summary>Tooltip when a card's automation quick action is disabled by Hands-off.</summary>
    internal const string BoardQuickActionPausedTip = "Automation paused (Hands-off) — resume from menu to run";

    /// <summary>Menu item to run the active column workflow now.</summary>
    internal const string BoardQuickActionRunColumnWorkflow = "Run column workflow now";

    /// <summary>Menu item to pause automation on a card.</summary>
    internal const string BoardQuickActionPauseAutomation = "Pause automation";

    /// <summary>Menu item to resume automation on a card.</summary>
    internal const string BoardQuickActionResumeAutomation = "Resume automation";

    /// <summary>Inline feedback after pausing automation on a card.</summary>
    internal const string BoardQuickActionPausedFeedback = "Automation paused";

    /// <summary>Inline feedback after resuming automation on a card.</summary>
    internal const string BoardQuickActionResumedFeedback = "Automation resumed";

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

    /// <summary>A banner's card was removed, or its board was archived, before the click.</summary>
    internal const string BoardCardGone = "That card is no longer on a board.";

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

    internal const string BoardNothingStarted = "Nothing was started.";

    internal const string BoardNotesFull = "With this text the card's notes would be over 8,000 characters. Nothing was written.";

    internal const string BoardNotesAdded = "The owner added to the card's notes. Read the card and go on.";

    /// <summary>Board mutation failure note.</summary>
    internal static string BoardActionFailed(string action, Error error) => $"Couldn't {action}. " + InstanceRefused(error);
}
