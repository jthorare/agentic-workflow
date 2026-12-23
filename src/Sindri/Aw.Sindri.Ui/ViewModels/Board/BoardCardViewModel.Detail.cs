namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Card detail panel fields and interactive actions (<see cref="BoardCardViewModel"/>, continued): priority, due date, labels, notes, Start, Move, Hands-off, Open in Rex, Open Link, Peek.</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>Priority choices for the Detail Panel picker.</summary>
    internal static readonly IReadOnlyList<string> PriorityChoices = ["None", "Low", "Medium", "High", "Urgent"];

    /// <summary>Editable priority level ("None", "Low", "Medium", "High", "Urgent").</summary>
    public string Priority
    {
        get;
        set
        {
            var normalized = string.IsNullOrWhiteSpace(value) ? "None" : value.Trim();
            if (string.Equals(field, normalized, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, normalized);
            RebuildVisualDerived();
        }
    } = "None";

    /// <summary>Editable due date text (e.g. "Dec 7", "Yesterday"), or empty.</summary>
    public string DueText
    {
        get;
        set
        {
            var clean = BoardText.Clean(value);
            if (string.Equals(field, clean, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, clean);
            RebuildVisualDerived();
        }
    } = string.Empty;

    /// <summary>Editable comma-separated labels (e.g. "feature, large").</summary>
    public string LabelsText
    {
        get;
        set
        {
            var clean = BoardText.Clean(value);
            if (string.Equals(field, clean, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, clean);
            RebuildVisualDerived();
        }
    } = string.Empty;

    /// <summary>Editable notes text shown in the Card Detail Panel.</summary>
    public string Notes
    {
        get;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(field, next, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, next);
            OnChanged(nameof(HasNotes));
        }
    } = string.Empty;

    /// <summary>True when the card has notes.</summary>
    public bool HasNotes => Notes.Length > 0;

    /// <summary>Selects this card and opens the right Card Detail Panel.</summary>
    internal void Select() => _ports.SelectCard?.Invoke(this);

    /// <summary>Opens the inline EmbeddedTerminalPane preview for this card.</summary>
    internal void Peek()
    {
        if (CanPeek)
        {
            _ports.PeekCard?.Invoke(this);
        }
    }

    /// <summary>Open in Rex: asks Sindri to focus the card's Rex block, or open its live tmux session in Rex. A refusal shows as the card's note; a second call before the answer does nothing.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when Sindri answered.</returns>
    internal async Task OpenInRex(CancellationToken cancellationToken)
    {
        if (_focusingRex || !CanOpenInRex)
        {
            return;
        }

        _focusingRex = true;
        try
        {
            NoteText = string.Empty;
            var failed = RexBlock is { } block
                ? await _ports.FocusRex(block, cancellationToken).ConfigureAwait(true)
                : PrimarySessionId is { Length: > 0 } session
                    ? await (_ports.FocusRexSession ?? _ports.FocusRex)(session, cancellationToken).ConfigureAwait(true)
                    : null;
            if (failed is not null)
            {
                NoteText = Labels.BoardRexFailed(failed);
            }
        }
        finally
        {
            _focusingRex = false;
        }
    }

    /// <summary>The popover's link button: opens the PR in the browser, only when its link is https; a second call before the answer does nothing.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when the system took the link.</returns>
    internal async Task<bool> OpenLink(CancellationToken cancellationToken)
    {
        if (_openingLink || Link is not { } link)
        {
            return false;
        }

        _openingLink = true;
        try
        {
            var opened = await _ports.OpenLink(link, cancellationToken).ConfigureAwait(true);
            NoteText = opened ? string.Empty : Labels.BoardLinkRefused;
            return opened;
        }
        finally
        {
            _openingLink = false;
        }
    }

    /// <summary>Clears the transient starting indicator before post-start metrics recompute.</summary>
    internal void FinishStarting() => IsStarting = false;

    /// <summary>Starts work on this card (launches/queues a Sindri run or item); guarded against double-clicks.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the start call finishes.</returns>
    internal async Task Start(CancellationToken cancellationToken)
    {
        if (_starting || !IsDraggable || _ports.StartCard is null)
        {
            return;
        }

        _starting = true;
        IsStarting = true;
        try
        {
            NoteText = string.Empty;
            if (await _ports.StartCard(this, cancellationToken).ConfigureAwait(true) is { } failed)
            {
                NoteText = Labels.BoardActionFailed("start this card", failed);
            }
        }
        finally
        {
            _starting = false;
            IsStarting = false;
        }
    }

    /// <summary>Moves this card to another column (auto-promoting PR-only cards); live-session cards are pinned and ignored. Guarded against double-clicks.</summary>
    /// <param name="targetColumn">The target column name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the move finishes.</returns>
    internal async Task MoveTo(string targetColumn, CancellationToken cancellationToken)
    {
        if (_moving || !IsDraggable || string.IsNullOrWhiteSpace(targetColumn) || string.Equals(Column, targetColumn, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (_ports.MoveCard is null)
        {
            ApplyColumn(targetColumn);
            return;
        }

        _moving = true;
        try
        {
            NoteText = string.Empty;
            if (await _ports.MoveCard(this, targetColumn, cancellationToken).ConfigureAwait(true) is { } failed)
            {
                NoteText = Labels.BoardActionFailed("move this card", failed);
            }
        }
        finally
        {
            _moving = false;
        }
    }

    /// <summary>Toggles this card's Hands-off flag; guarded against double-clicks.</summary>
    /// <param name="on">True to turn Hands-off on.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the toggle finishes.</returns>
    internal async Task SetHandsOff(bool on, CancellationToken cancellationToken)
    {
        if (_togglingHandsOff || !IsDraggable || IsHandsOff == on)
        {
            return;
        }

        if (_ports.SetHandsOff is null)
        {
            ApplyHandsOff(on);
            return;
        }

        _togglingHandsOff = true;
        try
        {
            NoteText = string.Empty;
            if (await _ports.SetHandsOff(this, on, cancellationToken).ConfigureAwait(true) is { } failed)
            {
                NoteText = Labels.BoardActionFailed("update Hands-off", failed);
            }
        }
        finally
        {
            _togglingHandsOff = false;
        }
    }

    private void AddDetailChips(List<BoardChip> chips)
    {
        if (!string.Equals(Priority, "None", StringComparison.OrdinalIgnoreCase))
        {
            var tone = Priority.ToUpperInvariant() switch
            {
                _ when IsDoneColumn => BoardTone.Neutral,
                "URGENT" => BoardTone.Error,
                "HIGH" => BoardTone.Waiting,
                _ => BoardTone.Neutral,
            };
            chips.Add(new BoardChip(Priority.ToLowerInvariant(), tone));
        }

        if (LabelsText.Length > 0)
        {
            foreach (var raw in LabelsText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(3))
            {
                if (raw.Length > 0)
                {
                    chips.Add(new BoardChip(raw, BoardTone.Neutral));
                }
            }
        }

        if (DueText.Length > 0)
        {
            var overdue = DueText.Contains("yesterday", StringComparison.OrdinalIgnoreCase) || DueText.Contains("overdue", StringComparison.OrdinalIgnoreCase);
            chips.Add(new BoardChip(DueText, overdue && !IsDoneColumn ? BoardTone.Error : BoardTone.Neutral));
        }
    }
}
