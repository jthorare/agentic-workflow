using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>
/// One card on the board (boards spec PR 4 + Ph4b Clawban UI parity): a stored card, an open PR no card holds (a PR-only card that auto-promotes on move/action), or a pinned live session.
/// Renders inline KEY + Title, priority/label/due chips, 4-stage lifecycle rail (Todo · Agent · PR · Merged), live status line, state glow border, and
/// working Clawban actions (Start, Review, Open in Rex, Peek, Move) plus right-drawer detail fields.
/// </summary>
internal sealed partial class BoardCardViewModel : ObservableObject
{
    private static readonly string[] _computed =
    [
        nameof(HasIssue), nameof(DisplayIssueTag), nameof(DisplayTitle), nameof(DisplayHeading), nameof(HasPr), nameof(ShowsPr), nameof(PrStateNote), nameof(HasPrStateNote), nameof(PrText), nameof(PrNumberText), nameof(PrTitle), nameof(PrDiffText), nameof(HasPrDiff), nameof(PrReviewLabel), nameof(HasPrReview), nameof(PrCiLabel), nameof(IsPrCiOk),
        nameof(IsLeftBehind), nameof(IsFailed), nameof(IsWaiting), nameof(IsActive), nameof(IsDoneColumn),
        nameof(WorkText), nameof(HasWork), nameof(CanOpenLink), nameof(LinkText), nameof(CanOpenInRex), nameof(RexTip),
        nameof(ShowStart), nameof(CanPeek), nameof(ShowMoveMenu), nameof(ReviewText),
        nameof(StatusLine), nameof(HasStatusLine), nameof(IsStatusActive), nameof(IsStatusWaiting), nameof(IsStatusFailed), nameof(IsStatusOk), nameof(IsStatusDone),
        nameof(HasLatestRun), nameof(IsRunChipRunning), nameof(IsRunChipWaiting), nameof(IsRunChipFailed), nameof(IsRunChipSucceeded),
        nameof(RunChipLabel), nameof(LatestRunText), nameof(LatestRunTooltip),
        nameof(StopReasonText), nameof(StopNextStep), nameof(HasStopReason), nameof(HasCardStopReason), nameof(StopDetail), nameof(HasStopDetail),
        nameof(WaitingQuestion), nameof(HasWaitingQuestion), nameof(HasLiveChatSession), nameof(HasAutoMoveNote),
        nameof(BranchText), nameof(HasBranch), nameof(PullRequestsHeadText), nameof(DetailAgentStatus),
    ];

    private readonly BoardCardPorts _ports;
    private BoardPrStatusView? _pr;
    private IReadOnlyList<string> _sessions = [];
    private int _working;
    private IReadOnlyList<string> _worktrees = [];
    private bool _focusingRex;
    private bool _openingLink;
    private bool _starting;
    private bool _moving;
    private bool _togglingHandsOff;

    /// <summary>A stored card.</summary>
    /// <param name="card">The card as served.</param>
    /// <param name="ports">What its actions call.</param>
    internal BoardCardViewModel(BoardCardView card, BoardCardPorts ports)
    {
        (_ports, Id) = (ports, card.Card.Id);
        Update(card);
    }

    /// <summary>A PR-only card.</summary>
    /// <param name="card">The open PR as served.</param>
    /// <param name="ports">What its actions call.</param>
    internal BoardCardViewModel(BoardPrOnlyCardView card, BoardCardPorts ports)
    {
        (_ports, Id, IsPrOnly) = (ports, card.Pr.Pr, true);
        Update(card);
    }

    /// <summary>A live-session card synthesized from an unbound session on the board's repo.</summary>
    /// <param name="card">The live session as served.</param>
    /// <param name="ports">What its actions call.</param>
    internal BoardCardViewModel(BoardSessionOnlyCardView card, BoardCardPorts ports)
    {
        (_ports, Id, IsSessionOnly) = (ports, card.Id, true);
        Update(card);
    }

    /// <summary>The card's id; a PR-only card's is its PR ('owner/name#42').</summary>
    public string Id { get; }

    /// <summary>The card's optimistic concurrency version.</summary>
    public long Version { get; private set; }

    /// <summary>The column it sits in.</summary>
    public string Column { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when this card sits in a Done column.</summary>
    public bool IsDoneColumn => BoardColumnViewModel.IsDoneName(Column);

    /// <summary>The title, cleaned.</summary>
    public string Title { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True for an open PR no card holds.</summary>
    public bool IsPrOnly { get; }

    /// <summary>True for a live agent session no stored card or PR holds.</summary>
    public bool IsSessionOnly { get; }

    /// <summary>True when the card is a read-side live session pinned to its column.</summary>
    public bool IsPinned => IsSessionOnly;

    /// <summary>False for a live-session card: read-side session state decides its column. PR-only cards can be dragged or advanced and auto-promote into stored cards.</summary>
    public bool IsDraggable => !IsPinned;

    /// <summary>Display label of the live session's provider (e.g. "Claude Code", "Antigravity"), or empty.</summary>
    public string ProviderLabel { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Live session state ("running", "asking", "idle", "unknown"), or empty.</summary>
    public string SessionState { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Key discriminator for the hub's card cache.</summary>
    internal int CardKind => IsPrOnly ? 1 : IsSessionOnly ? 2 : 0;

    /// <summary>True when the Move menu can move this card.</summary>
    public bool ShowMoveMenu => IsDraggable;

    /// <summary>True when the owner took the card out of automation.</summary>
    public bool IsHandsOff { get; private set => Set(ref field, value); }

    /// <summary>True while this card is open in the right Card Detail Panel.</summary>
    public bool IsSelected { get; set => Set(ref field, value); }

    /// <summary>The tracker issue the card stands for, or empty.</summary>
    public string IssueKey { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the card names an issue.</summary>
    public bool HasIssue => IssueKey.Length > 0;

    /// <summary>True when the card has an open PR.</summary>
    public bool HasPr => _pr is not null;

    /// <summary>"owner/name#42 · author", cleaned; the reference alone for a linked PR with no state; empty without a PR.</summary>
    public string PrText => _pr is null ? PrimaryPr : BoardText.Clean(_pr.Author) is { Length: > 0 } author ? BoardText.Clean(_pr.Pr) + " · " + author : BoardText.Clean(_pr.Pr);

    /// <summary>Short PR number label ("#42"), or empty without a PR.</summary>
    public string PrNumberText => ExtractPrNumber(_pr?.Pr ?? PrimaryPr);

    /// <summary>The PR's own title, or the card title when the PR title is empty.</summary>
    public string PrTitle => _pr is null ? string.Empty : BoardText.Clean(_pr.Title) is { Length: > 0 } clean ? clean : Title;

    /// <summary>Formatted PR diff stats ("+342 -51"), or empty when not served.</summary>
    public string PrDiffText => _pr is { Additions: { } add, Deletions: { } del } ? string.Create(CultureInfo.InvariantCulture, $"+{add} -{del}") : string.Empty;

    /// <summary>True when PR diff stats are available.</summary>
    public bool HasPrDiff => PrDiffText.Length > 0;

    /// <summary>Plain-word review status for the PR popover and detail drawer.</summary>
    public string PrReviewLabel => Labels.BoardReview(_pr?.Review);

    /// <summary>True when there is a review status to display.</summary>
    public bool HasPrReview => PrReviewLabel.Length > 0;

    /// <summary>Plain-word CI status for the PR popover and detail drawer.</summary>
    public string PrCiLabel => _pr is null ? string.Empty : Labels.BoardCi(_pr.Ci);

    /// <summary>True when the CI word draws in green: never for a failing one, which a done card draws without a color.</summary>
    public bool IsPrCiOk => !IsFailed && !string.Equals(_pr?.Ci, "fail", StringComparison.Ordinal);

    /// <summary>The PR's radar bucket, or null when it isn't left behind.</summary>
    public BoardBucket? Bucket { get; private set => Set(ref field, value); }

    /// <summary>True when the radar counts the card: it has a bucket and the owner didn't take it out of automation.</summary>
    public bool IsLeftBehind => Bucket is not null && !IsHandsOff;

    /// <summary>The card's chips: PR only, Hands-off, Draft, Priority, Labels, Due, radar bucket, review state, CI and Conflicts.</summary>
    public IReadOnlyList<BoardChip> Chips { get; private set => Set(ref field, value); } = [];

    /// <summary>The 4-stage Clawban lifecycle rail: Todo · Agent · PR · Merged.</summary>
    public IReadOnlyList<BoardLifecycleStage> Stages { get; private set => Set(ref field, value); } = [];

    /// <summary>True when the PR is broken (failing check or conflict) or the latest workflow run failed (the red border). Never for a done card, where nothing is left to fix, or while a run waits on the owner.</summary>
    public bool IsFailed => !IsDoneColumn && !IsRunWaiting && ((_pr is not null && (string.Equals(_pr.Ci, "fail", StringComparison.Ordinal) || _pr.Conflict == true)) || IsRunFailed);

    /// <summary>True when the PR waits on a reviewer or on the author after a review, a live session is asking, or a workflow run waits on the owner (the amber border). A done card waits only on a live session that asks.</summary>
    public bool IsWaiting => !IsFailed && (
        (IsSessionOnly && string.Equals(SessionState, "asking", StringComparison.OrdinalIgnoreCase))
        || IsSessionAsking
        || (!IsDoneColumn && (IsRunWaiting
            || (_pr is not null && (string.Equals(_pr.Review, "waiting", StringComparison.Ordinal) || string.Equals(_pr.Review, "changes_requested", StringComparison.Ordinal))))));

    /// <summary>True when a session or workflow run works on it and nothing is in its way (the blue border).</summary>
    public bool IsActive => !IsFailed && !IsWaiting && (
        IsSessionOnly ? string.Equals(SessionState, "running", StringComparison.OrdinalIgnoreCase)
        : (IsAtWork || IsStarting));

    // a linked session alone says nothing: its agent may be idle or gone
    private bool IsAtWork => _working > 0 || IsRunRunning;

    /// <summary>True while a Start action is in flight.</summary>
    public bool IsStarting
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            RaiseComputed();
        }
    }

    /// <summary>True when the Start button shows on a stored card not yet active or done.</summary>
    public bool ShowStart => IsDraggable && !IsDoneColumn && SessionCount == 0 && !ShowsPr && !IsStarting;

    /// <summary>True when a live-session card has a tmux host and can stream an inline Peek terminal.</summary>
    private bool TmuxBacked { get; set; }

    /// <summary>True when the inline Peek terminal button is available.</summary>
    public bool CanPeek => IsSessionOnly ? TmuxBacked : (CanOpenInRex || SessionCount > 0);

    /// <summary>How many sessions are linked to the card or its PR.</summary>
    public int SessionCount { get; private set => Set(ref field, value); }

    /// <summary>How many tracked worktrees the card or its PR has.</summary>
    public int WorktreeCount { get; private set => Set(ref field, value); }

    /// <summary>"2 sessions · 1 worktree"; empty when it has neither.</summary>
    public string WorkText => string.Join(" · ", new[] { SessionCount > 0 ? Labels.BoardSessions(SessionCount) : string.Empty, WorktreeCount > 0 ? Labels.BoardWorktrees(WorktreeCount) : string.Empty }.Where(static t => t.Length > 0));

    /// <summary>True when there is a sessions or worktrees line.</summary>
    public bool HasWork => SessionCount > 0 || WorktreeCount > 0;

    /// <summary>The first worktree or branch name for the Detail Panel.</summary>
    public string BranchText => _worktrees.Count > 0 ? BoardText.Clean(_worktrees[0]) : string.Empty;

    /// <summary>True when a worktree/branch name is known.</summary>
    public bool HasBranch => BranchText.Length > 0;

    /// <summary>The live Clawban status line under the lifecycle rail.</summary>
    public string StatusLine => BuildStatusLine();

    /// <summary>True when the card has a live status line to draw.</summary>
    public bool HasStatusLine => StatusLine.Length > 0;

    /// <summary>True when the status line draws in blue (agent working).</summary>
    public bool IsStatusActive => IsActive && !IsDoneColumn && !IsPrMerged;

    /// <summary>True when the status line draws in amber (waiting for you).</summary>
    public bool IsStatusWaiting => IsWaiting && !IsDoneColumn && !IsPrMerged;

    /// <summary>True when the status line draws in red (failing CI / conflicts).</summary>
    public bool IsStatusFailed => IsFailed && !IsDoneColumn && !IsPrMerged;

    /// <summary>True when the status line draws in green (PR open and healthy).</summary>
    public bool IsStatusOk => !IsStatusActive && !IsStatusWaiting && !IsStatusFailed && !IsDoneColumn && !IsPrMerged && HasPr;

    /// <summary>True when the status line draws in violet (the PR merged).</summary>
    public bool IsStatusDone => IsPrMerged;

    /// <summary>The card's accessible name: its tags, title, PR and states in one sentence.</summary>
    public string Name { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The PR's link when it is https, else null.</summary>
    public Uri? Link { get; private set => Set(ref field, value); }

    /// <summary>True when the popover's link button has a link to open.</summary>
    public bool CanOpenLink => Link is not null;

    /// <summary>The link as text for the popover; the no-link sentence when there is none.</summary>
    public string LinkText => Link?.AbsoluteUri ?? Labels.BoardNoLink;

    /// <summary>The Rex block a session of the card or its PR runs in, or null when none is known.</summary>
    public string? RexBlock { get; private set => Set(ref field, value); }

    /// <summary>The first live linked session id (preferring an active workflow launch session), if any.</summary>
    internal string? PrimarySessionId =>
        LatestRunLaunchSession.Length > 0 ? LatestRunLaunchSession
        : _sessions.Count > 0 ? _sessions[0]
        : null;

    /// <summary>True when the card has a live terminal session that can stream inside the side rail chat.</summary>
    public bool HasLiveChatSession => !string.IsNullOrWhiteSpace(PrimarySessionId) && (!IsSessionOnly || TmuxBacked);

    /// <summary>True when Open in Rex has a linked Rex block or a live session that Sindri can open in Rex.</summary>
    public bool CanOpenInRex => RexBlock is not null || HasLiveChatSession;

    /// <summary>Why Open in Rex is off; null while it is on, so no empty tip shows.</summary>
    public string? RexTip => CanOpenInRex ? null : Labels.BoardRexOff;

    /// <summary>What the last action said when it failed; empty otherwise.</summary>
    public string NoteText
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasNote));
        }
    } = string.Empty;

    /// <summary>True when there is a note.</summary>
    public bool HasNote => NoteText.Length > 0;

    /// <summary>The blue Review button text ("Review" or "Review N").</summary>
    public string ReviewText => Labels.BoardReviewCount(HasPr ? 1 : 0);

    /// <summary>Detail panel heading for pull requests.</summary>
    public string PullRequestsHeadText => Labels.BoardPullRequestsHead(ShowsPr ? 1 : 0);

    /// <summary>Detail panel agent status pill word.</summary>
    public string DetailAgentStatus =>
        IsFailed ? "Failed"
        : IsWaiting ? "Waiting"
        : IsSessionOnly ? (IsActive ? "Running" : "Idle")
        : IsActive ? "Working"
        : IsPrMerged ? "Merged"
        : IsDoneColumn ? "Done"
        : HasPr ? "PR open"
        : "Idle";
}
