using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Clawban-style Quick Action button and menu state on a stored board card (<see cref="BoardCardViewModel"/>, continued).</summary>
internal sealed partial class BoardCardViewModel
{
    private static readonly string[] _quickActionProps =
    [
        nameof(PrimaryQuickAction),
        nameof(HasPrimaryQuickAction),
        nameof(ShowQuickAction),
        nameof(ShowPanelPrimary),
        nameof(PanelMenuText),
        nameof(ColumnMenuText),
        nameof(CanRunPrimaryQuickAction),
        nameof(CanOpenQuickActionMenu),
        nameof(PrimaryQuickActionLabel),
        nameof(PrimaryQuickActionDisplayText),
        nameof(PrimaryQuickActionName),
        nameof(PrimaryQuickActionTip),
        nameof(IsPrimaryQuickActionWorkflow),
        nameof(ShowQuickActionWorkflowGlyph),
        nameof(QuickActionMenuItems),
    ];

    private bool _runningQuickAction;

    /// <summary>The card's primary PR identifier ('owner/name#42'), or empty when none is bound.</summary>
    internal string PrimaryPr { get; private set; } = string.Empty;

    /// <summary>Resolved primary 1-click Quick Action for this card's current column, or null when none applies.</summary>
    public BoardCardQuickAction? PrimaryQuickAction { get; private set; }

    /// <summary>Resolved secondary Quick Action menu entries for this card.</summary>
    public IReadOnlyList<BoardCardQuickAction> QuickActionMenuItems { get; private set; } = [];

    /// <summary>True while a quick action call is in flight (disables controls to prevent double-submit).</summary>
    public bool IsRunningQuickAction
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            RaiseQuickActionChanged();
        }
    }

    /// <summary>Brief inline feedback after a quick action succeeds (e.g. "Started bug-to-pr"); empty at rest.</summary>
    public string QuickActionStatusText
    {
        get;
        private set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(HasQuickActionStatus));
        }
    } = string.Empty;

    /// <summary>True when there is inline quick-action confirmation feedback to display.</summary>
    public bool HasQuickActionStatus => QuickActionStatusText.Length > 0;

    /// <summary>True when the Quick Action split pill should appear (every stored card).</summary>
    public bool ShowQuickAction => IsDraggable && (HasPrimaryQuickAction || QuickActionMenuItems.Count > 0);

    /// <summary>True when this card has a primary 1-click Quick Action button.</summary>
    public bool HasPrimaryQuickAction => PrimaryQuickAction is not null;

    /// <summary>True when the primary Quick Action can be invoked right now.</summary>
    public bool CanRunPrimaryQuickAction =>
        PrimaryQuickAction is { } action
        && !IsRunningQuickAction
        && !(action.Kind == BoardCardQuickActionKind.Wake && (!CanStart || HasStartResult))
        && (!IsHandsOff || action.Kind is BoardCardQuickActionKind.OpenLink or BoardCardQuickActionKind.Wake);

    /// <summary>True when the secondary Quick Action menu chevron can be opened right now.</summary>
    public bool CanOpenQuickActionMenu => IsDraggable && !IsRunningQuickAction && QuickActionMenuItems.Count > 0;

    /// <summary>Resolved label of the primary Quick Action, or empty when none.</summary>
    public string PrimaryQuickActionLabel => PrimaryQuickAction?.Label ?? string.Empty;

    /// <summary>Text drawn inside the primary Quick Action button ("Running…" while in flight).</summary>
    public string PrimaryQuickActionDisplayText => IsRunningQuickAction ? Labels.BoardQuickActionRunning : PrimaryQuickActionLabel;

    /// <summary>Accessible name of the primary Quick Action button.</summary>
    public string PrimaryQuickActionName => PrimaryQuickActionLabel;

    /// <summary>Tooltip explaining what the primary Quick Action does (or why Hands-off paused it).</summary>
    public string? PrimaryQuickActionTip =>
        PrimaryQuickAction is not { } action ? null
        : IsHandsOff && action.Kind != BoardCardQuickActionKind.OpenLink ? Labels.BoardQuickActionPausedTip
        : action.Tooltip;

    /// <summary>True when the primary Quick Action dispatches a workflow directly.</summary>
    public bool IsPrimaryQuickActionWorkflow => PrimaryQuickAction?.Kind == BoardCardQuickActionKind.RunWorkflow;

    /// <summary>True when the lightning glyph should show beside the primary Quick Action label.</summary>
    public bool ShowQuickActionWorkflowGlyph => IsPrimaryQuickActionWorkflow && !IsRunningQuickAction;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>Accessible name of the Quick Action chevron menu button.</summary>
    public string QuickActionMenuName => Labels.BoardQuickActionMenuName;

    /// <summary>Tooltip of the Quick Action chevron menu button.</summary>
    public string QuickActionMenuTip => Labels.BoardQuickActionMenuTip;
#pragma warning restore CA1822, MA0041

    /// <summary>Re-resolves primary and menu quick actions from the card's current state and board context.</summary>
    internal void RefreshQuickAction()
    {
        PrimaryQuickAction = BoardCardQuickActionResolver.ResolvePrimary(this, _quickActionContext);
        QuickActionMenuItems = BoardCardQuickActionResolver.ResolveMenu(this, _quickActionContext);
        RaiseQuickActionChanged();
        RefreshAdvance();
    }

    /// <summary>Runs the card's resolved primary Quick Action; guarded against double-submit and Hands-off automation blocks.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the action finishes.</returns>
    internal Task RunPrimaryQuickActionAsync(CancellationToken cancellationToken) =>
        CanRunPrimaryQuickAction && PrimaryQuickAction is { } action
            // why: not ExecuteQuickActionAsync, whose button says "Running…": a busy Resume keeps its word
            ? action.Kind == BoardCardQuickActionKind.Wake ? Start(cancellationToken, resumes: AgentEnded && !ConversationLost) : ExecuteQuickActionAsync(action, cancellationToken)
            : Task.CompletedTask;

    /// <summary>Executes one Quick Action (primary or menu item), updating in-flight state and inline feedback or error. A move into a done column may ask first.</summary>
    /// <param name="action">The action to execute.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the action finishes.</returns>
    internal async Task ExecuteQuickActionAsync(BoardCardQuickAction action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (IsBusyFor(action) || !IsDraggable || (IsHandsOff && action.IsAutomation))
        {
            return;
        }

        if (action.Kind != BoardCardQuickActionKind.MoveToColumn || !AsksBeforeAdvance(action.TargetColumn))
        {
            await RunQuickActionAsync(action, cancellationToken).ConfigureAwait(true);
        }
    }

    // a second move waits for the first one, however that was started
    private bool IsBusyFor(BoardCardQuickAction action) => _runningQuickAction || (_moving && action.Kind == BoardCardQuickActionKind.MoveToColumn);

    private async Task RunQuickActionAsync(BoardCardQuickAction action, CancellationToken cancellationToken)
    {
        KeepColumn();
        _runningQuickAction = true;
        IsRunningQuickAction = true;
        NoteText = string.Empty;
        QuickActionStatusText = string.Empty;
        try
        {
            await DispatchQuickActionAsync(action, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _runningQuickAction = false;
            IsRunningQuickAction = false;
        }
    }

    private Task DispatchQuickActionAsync(BoardCardQuickAction action, CancellationToken cancellationToken) => action.Kind switch
    {
        BoardCardQuickActionKind.RunWorkflow => ExecuteWorkflowQuickActionAsync(action.WorkflowSlug, cancellationToken),
        BoardCardQuickActionKind.MoveToColumn => ExecuteMoveQuickActionAsync(action.TargetColumn, cancellationToken),
        BoardCardQuickActionKind.ToggleHandsOff => ExecuteHandsOffQuickActionAsync(action.HandsOffValue ?? !IsHandsOff, cancellationToken),
        BoardCardQuickActionKind.OpenLink => ExecuteOpenLinkQuickActionAsync(cancellationToken),
        BoardCardQuickActionKind.OpenInRex => OpenInRex(cancellationToken),
        BoardCardQuickActionKind.RemoveFromBoard => ExecuteRemoveQuickActionAsync(cancellationToken),
        BoardCardQuickActionKind.Wake => Task.CompletedTask,   // never here: RunPrimaryQuickActionAsync runs Start
        _ => Task.CompletedTask,
    };

    private async Task ExecuteWorkflowQuickActionAsync(string? slug, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(slug) || _ports.RunWorkflow is null)
        {
            return;
        }

        var started = await _ports.RunWorkflow(this, slug, cancellationToken).ConfigureAwait(true);
        if (started.IsError)
        {
            NoteText = Labels.BoardActionFailed($"run {slug}", started.Error);
            return;
        }

        QuickActionStatusText = FormatWorkflowOutcome(slug, started.Value);
    }

    private static string MovedTo(string column) => $"Moved to {column}";

    // "Moved to To Do" is wrong once the card left To Do, as Auto-move does by itself (issue 5567)
    private void ForgetMoveOf(string before, string now)
    {
        if (!string.Equals(before, now, StringComparison.OrdinalIgnoreCase) && string.Equals(QuickActionStatusText, MovedTo(before), StringComparison.OrdinalIgnoreCase))
        {
            QuickActionStatusText = string.Empty;
        }
    }

    private async Task ExecuteMoveQuickActionAsync(string? targetColumn, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(targetColumn) || string.Equals(Column, targetColumn, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (_ports.MoveCard is null)
        {
            ApplyColumn(targetColumn);
            QuickActionStatusText = MovedTo(targetColumn);
            return;
        }

        if (await _ports.MoveCard(this, targetColumn, cancellationToken).ConfigureAwait(true) is { } failed)
        {
            NoteText = Labels.BoardActionFailed($"move to {targetColumn}", failed);
            return;
        }

        QuickActionStatusText = MovedTo(targetColumn);
    }

    private async Task ExecuteRemoveQuickActionAsync(CancellationToken cancellationToken)
    {
        if (_ports.RemoveCard is not null && await _ports.RemoveCard(this, cancellationToken).ConfigureAwait(true) is { } failed)
        {
            NoteText = Labels.BoardActionFailed("remove the card", failed);
        }
    }

    private async Task ExecuteHandsOffQuickActionAsync(bool on, CancellationToken cancellationToken)
    {
        if (IsHandsOff == on)
        {
            return;
        }

        if (_ports.SetHandsOff is null)
        {
            ApplyHandsOff(on);
            QuickActionStatusText = on ? Labels.BoardQuickActionPausedFeedback : Labels.BoardQuickActionResumedFeedback;
            return;
        }

        if (await _ports.SetHandsOff(this, on, cancellationToken).ConfigureAwait(true) is { } failed)
        {
            NoteText = Labels.BoardActionFailed("update Hands-off", failed);
            return;
        }

        QuickActionStatusText = on ? Labels.BoardQuickActionPausedFeedback : Labels.BoardQuickActionResumedFeedback;
    }

    private async Task ExecuteOpenLinkQuickActionAsync(CancellationToken cancellationToken)
    {
        if (Link is not { } link)
        {
            return;
        }

        if (!await _ports.OpenLink(link, cancellationToken).ConfigureAwait(true))
        {
            NoteText = Labels.BoardLinkRefused;
        }
    }

    private static string FormatWorkflowOutcome(string slug, WorkflowRunStarted started) => started.Status switch
    {
        "queued" => $"Queued {slug}",
        "skipped" when BoardText.Clean(started.Reason) is { Length: > 0 } reason => $"Skipped {slug}: {reason}",
        "skipped" => $"Skipped {slug}",
        _ => $"Started {slug}",
    };

    private void RaiseQuickActionChanged()
    {
        foreach (var prop in _quickActionProps)
        {
            OnChanged(prop);
        }
    }
}
