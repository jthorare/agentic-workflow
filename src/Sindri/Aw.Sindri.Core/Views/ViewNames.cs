namespace Aw.Sindri.Core.Views;

/// <summary>The view tables (a fixed set: an adapter never builds a table name from input).</summary>
public static class ViewNames
{
    /// <summary>Each service's last run.</summary>
    public const string Services = "services";

    /// <summary>The approved and live profile.</summary>
    public const string Profile = "profile";

    /// <summary>Work items, keyed by item id.</summary>
    public const string Items = "items";

    /// <summary>Tracker aliases, keyed by alias: the item each one names.</summary>
    public const string ItemAliases = "item-aliases";

    /// <summary>Each item's timeline, keyed '&lt;itemId&gt;/&lt;sequence:D19&gt;'.</summary>
    public const string ItemTimeline = "item-timeline";

    /// <summary>Filed requests, keyed by request id (API P4).</summary>
    public const string Requests = "requests";

    /// <summary>Decisions, keyed by decision id (API P4).</summary>
    public const string Decisions = "decisions";

    /// <summary>The human's list, keyed by the row's id (API P4).</summary>
    public const string NeedsYou = "needs_you";

    /// <summary>Jobs, keyed by job id (API P6).</summary>
    public const string Jobs = "jobs";

    /// <summary>Launches, keyed by launch id (API P10a).</summary>
    public const string Launches = "launches";

    /// <summary>The newest built code index per repo (code index spec §8), folded from 'codeindex.built'.</summary>
    public const string CodeIndex = "code-index";

    /// <summary>How each model has done at each state of each recipe version (model-pick spec §7.2), keyed by ModelHistoryKeys.For.</summary>
    public const string ModelHistory = "model-history";

    /// <summary>What the model-history fold remembers to join a run to its model and recipe: registered hashes, started instances, launches and completed runs.</summary>
    public const string ModelRuns = "model-runs";

    /// <summary>Attached and hand-made projects, keyed by project id (projects page spec §5.2).</summary>
    public const string ProjectAttached = "project-attached";

    /// <summary>Whether a led Linear project is hidden, keyed by its Linear key (projects page spec §5.2).</summary>
    public const string ProjectHidden = "project-hidden";

    /// <summary>Graph runs, keyed by run id (issue 2258, PR 6), folded from the six 'workflow.run.*' and 'workflow.node.*' events.</summary>
    public const string WorkflowRuns = "workflow-runs";

    /// <summary>The owner's todos (todo spec §4.2): a row per todo, keyed by its id.</summary>
    public const string Todo = "todo";

    /// <summary>What each item is linked to (a tracker issue, a pull request, a graph run), keyed '&lt;item&gt;/&lt;kind&gt;/&lt;record&gt;'.</summary>
    public const string ItemLinks = "item-links";

    /// <summary>The Home page's rows (home spec §3.1), keyed by the row's id, folded from the 'home.*' events.</summary>
    public const string HomeRows = "home-rows";

    /// <summary>The edges between Home objects the rank reads (home spec §4.1), keyed '&lt;from&gt;|&lt;to&gt;|&lt;edge&gt;'.</summary>
    public const string HomeLinks = "home-links";

    /// <summary>The boards (views.db 0018), keyed by board id, folded from 'board.created'.</summary>
    public const string Boards = "boards";

    /// <summary>The cards on the boards (views.db 0018), keyed by card id, folded from the 'board.card.*' events.</summary>
    public const string BoardCards = "board-cards";

    /// <summary>Each card's history (views.db 0019, issue 5247), keyed '&lt;card&gt;/&lt;sequence:D19&gt;', folded from the 'board.card.*' events: its links and every change.</summary>
    public const string BoardCardHistory = "board-card-history";

    /// <summary>Confirmed replies by card and ledger sequence.</summary>
    public const string BoardCardReplies = "board-card-replies";

    /// <summary>Column-to-workflow bindings on boards (views.db 0020, issue 5248), keyed by binding id, folded from 'board.binding.*'.</summary>
    public const string BoardBindings = "board-bindings";

    /// <summary>Where each question stands with the inbox triage (views.db 0021, Boards PR 7), keyed by the question's needs-you row id, folded from 'workflow.question', 'workflow.answered' and 'triage.reopened'.</summary>
    public const string InboxTriage = "inbox-triage";

    /// <summary>What each agent session works on (views.db 0018), keyed by session id, folded from 'session.linked' and 'session.unlinked'.</summary>
    public const string SessionLinks = "session-links";

    /// <summary>The worktrees Sindri tracks (views.db 0018), keyed by worktree id, folded from the 'worktree.*' events and 'board.pr.closed'.</summary>
    public const string Worktrees = "worktrees";

    /// <summary>Every view that has a table.</summary>
    public static IReadOnlyList<string> All { get; } = [CodeIndex, Services, Profile, Items, ItemAliases, ItemTimeline, Requests, Decisions, NeedsYou, Jobs, Launches, ModelHistory, ModelRuns, ProjectAttached, ProjectHidden, WorkflowRuns, ItemLinks, Todo, HomeRows, HomeLinks, Boards, BoardCards, SessionLinks, Worktrees, BoardCardHistory, BoardCardReplies, BoardBindings, InboxTriage];
}
