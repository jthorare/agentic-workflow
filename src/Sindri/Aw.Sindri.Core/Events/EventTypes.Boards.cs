namespace Aw.Sindri.Core.Events;

/// <summary>The board, session-link and worktree event types (boards spec, views.db 0018), split out of EventTypes for its file-length limit.</summary>
public static partial class EventTypes
{
    /// <summary>A board was created.</summary>
    public const string BoardCreated = "board.created";

    /// <summary>A card was added to a board.</summary>
    public const string BoardCardAdded = "board.card.added";

    /// <summary>A card moved to another column.</summary>
    public const string BoardCardMoved = "board.card.moved";

    /// <summary>A card was bound to a PR, or unbound.</summary>
    public const string BoardCardPrBound = "board.card.pr.bound";

    /// <summary>A card's flags changed (hands off).</summary>
    public const string BoardCardFlagsSet = "board.card.flags.set";

    /// <summary>A card's notes, priority, due date or labels changed (issue 5808).</summary>
    public const string BoardCardDetailsSet = "board.card.details.set";

    /// <summary>A card's title or issue key changed (issue 5247).</summary>
    public const string BoardCardUpdated = "board.card.updated";

    /// <summary>A card was linked to a PR, run, session, branch or piece of evidence (issue 5247).</summary>
    public const string BoardCardLinked = "board.card.linked";

    /// <summary>A card asked for a link another card holds (issue 5247, SND-CARD-001).</summary>
    public const string BoardCardLinkConflicted = "board.card.link.conflicted";

    /// <summary>A card was reopened (issue 5247).</summary>
    public const string BoardCardReopened = "board.card.reopened";

    /// <summary>A card's pull request merged through Sindri's own call (issue 6029).</summary>
    public const string BoardCardMerged = "board.card.merged";

    /// <summary>Sindri recorded the outcome of a card's check or pack.</summary>
    public const string BoardCardProofRecorded = "board.card.proof.recorded";

    /// <summary>The owner said what a card's proof has to show.</summary>
    public const string BoardCardProofPolicySet = "board.card.proof-policy.set";

    /// <summary>A person made a screen's new picture the one to compare with.</summary>
    public const string BoardCardProofBaselineAccepted = "board.card.proof.baseline.accepted";

    /// <summary>A merge was asked for and the forge gave no answer (issue 6029).</summary>
    public const string BoardCardMergeUnanswered = "board.card.merge.unanswered";

    /// <summary>Records board.card.reply.requested.</summary>
    public const string BoardCardReplyRequested = "board.card.reply.requested";

    /// <summary>Records board.card.replied.</summary>
    public const string BoardCardReplied = "board.card.replied";

    /// <summary>Records board.card.reply.rejected.</summary>
    public const string BoardCardReplyRejected = "board.card.reply.rejected";

    /// <summary>Records board.card.reply.reconciled.</summary>
    public const string BoardCardReplyReconciled = "board.card.reply.reconciled";

    /// <summary>A card was removed from its board.</summary>
    public const string BoardCardRemoved = "board.card.removed";

    /// <summary>The owner took a card off its board, or put it back; nothing is deleted.</summary>
    public const string BoardCardArchiveSet = "board.card.archive.set";

    /// <summary>A card's own agent was stopped for a workflow step.</summary>
    public const string BoardCardAgentStopped = "board.card.agent.stopped";

    /// <summary>A column's skill went to the card's agent.</summary>
    public const string BoardColumnStarted = "board.column.started";

    /// <summary>The brief of a column without a skill went to the card's agent.</summary>
    public const string BoardColumnBriefSent = "board.column.brief.sent";

    /// <summary>The card's agent said how a column's skill ended.</summary>
    public const string BoardColumnReported = "board.column.reported";

    /// <summary>A PR bound to a tracked worktree closed or merged: its worktrees become reclaimable for the clean sweep (D14).</summary>
    public const string BoardPrClosed = "board.pr.closed";

    /// <summary>A session was linked to what it works on.</summary>
    public const string SessionLinked = "session.linked";

    /// <summary>A session's link was removed.</summary>
    public const string SessionUnlinked = "session.unlinked";

    /// <summary>Sindri started tracking a worktree.</summary>
    public const string WorktreeTracked = "worktree.tracked";

    /// <summary>A tracked worktree was bound to a PR, or unbound.</summary>
    public const string WorktreePrBound = "worktree.pr.bound";

    /// <summary>A tracked worktree was removed.</summary>
    public const string WorktreeReleased = "worktree.released";

    /// <summary>The collision radar found two active worktrees that change the same files or one Terraform root (#5511 PR 4).</summary>
    public const string CollisionDetected = "collision.detected";

    /// <summary>The owner asked to focus a Rex block, and it did or did not work (audit row, not public).</summary>
    public const string RexFocusAttempted = "rex.focus.attempted";

    /// <summary>The owner asked to sync a board's live wall to Rex (audit row, not public).</summary>
    public const string RexWallSynced = "rex.wall.synced";

    /// <summary>A board's settings changed (such as `auto_move`; issue 5248).</summary>
    public const string BoardSettingsUpdated = "board.settings.updated";

    /// <summary>A manual board was set to follow the connected Linear user's assigned issues.</summary>
    public const string BoardAssigneeSet = "board.assignee.set";

    /// <summary>A complete read of the assigned issues published a board's members.</summary>
    public const string BoardAssigneeSynced = "board.assignee.synced";

    /// <summary>A board was archived or restored.</summary>
    public const string BoardArchived = "board.archived";

    /// <summary>A column-to-workflow binding was created or updated on a board (issue 5248).</summary>
    public const string BoardBindingSaved = "board.binding.saved";

    /// <summary>A column's skills were saved. Its own word, so a build from before them skips the rule.</summary>
    public const string BoardColumnRuleSaved = "board.column.rule.saved";

    /// <summary>A board column-to-workflow binding was paused, resumed or disabled (issue 5248).</summary>
    public const string BoardBindingStateSet = "board.binding.state.set";

    /// <summary>A board column-to-workflow binding dispatched a workflow run for a card transition (durable dedupe record; issue 5248).</summary>
    public const string BoardBindingDispatched = "board.binding.dispatched";

    /// <summary>The one decision about the card of a run that a board binding started (issue 5567): moved to the outcome column, or left with a reason.</summary>
    public const string BoardBindingSettled = "board.binding.settled";

    /// <summary>A poll saw a merge, review, finished checks or new conflict on a pull request of a repository a card links (issue 5730); only with 'workflow.poll.observeBoardPrs'.</summary>
    public const string BoardPrObserved = "board.pr.observed";

    /// <summary>A page was published or replaced with a new version on a board or card (W39, #6098).</summary>
    public const string CanvasPublished = "canvas.published";

    /// <summary>A page was removed from its board or card (W39, #6098).</summary>
    public const string CanvasRemoved = "canvas.removed";
}
