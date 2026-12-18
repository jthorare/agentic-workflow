using System.Collections.ObjectModel;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The right Card Detail Panel and inline terminal Peek overlay (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>Columns available on the current board (for the Detail Panel Status picker and Move menu).</summary>
    public ObservableCollection<string> AvailableColumns { get; } = [];

    /// <summary>The card open in the right Card Detail Panel, or null when the panel is closed.</summary>
    public BoardCardViewModel? SelectedCard
    {
        get;
        private set
        {
            if (ReferenceEquals(field, value))
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(HasSelectedCard));
        }
    }

    /// <summary>True while the right Card Detail Panel is open.</summary>
    public bool HasSelectedCard => SelectedCard is not null;

    /// <summary>The card currently previewed in the inline EmbeddedTerminalPane, or null when closed.</summary>
    public BoardCardViewModel? PeekCard
    {
        get;
        private set
        {
            if (ReferenceEquals(field, value))
            {
                return;
            }

            Set(ref field, value);
            Changed(nameof(HasPeek), nameof(PeekTitle));
        }
    }

    /// <summary>True while the inline EmbeddedTerminalPane peek overlay is open.</summary>
    public bool HasPeek => PeekCard is not null;

    /// <summary>Header title for the inline Peek pane.</summary>
    public string PeekTitle => PeekCard is not { } card ? string.Empty : card.HasIssue ? $"{card.IssueKey} · {card.Title}" : card.Title;

    /// <summary>View model backing the inline EmbeddedTerminalPane when peeking a card's session.</summary>
    public TerminalViewViewModel PeekTerminal { get; } = new(TimeProvider.System, OperatingSystem.IsMacOS());

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>Priority choices for the Detail Panel Priority picker.</summary>
    public IReadOnlyList<string> PriorityChoices => BoardCardViewModel.PriorityChoices;

    /// <summary>Detail panel close button accessible name.</summary>
    public string DetailCloseName => Labels.BoardDetailClose;

    /// <summary>Detail panel Status label.</summary>
    public string DetailStatusLabel => Labels.BoardDetailStatus;

    /// <summary>Detail panel Priority label.</summary>
    public string DetailPriorityLabel => Labels.BoardDetailPriority;

    /// <summary>Detail panel Due label.</summary>
    public string DetailDueLabel => Labels.BoardDetailDue;

    /// <summary>Detail panel Due placeholder.</summary>
    public string DetailDuePrompt => Labels.BoardDetailDuePrompt;

    /// <summary>Detail panel Labels label.</summary>
    public string DetailLabelsLabel => Labels.BoardDetailLabels;

    /// <summary>Detail panel Labels placeholder.</summary>
    public string DetailLabelsPrompt => Labels.BoardDetailLabelsPrompt;

    /// <summary>Detail panel Hands-off switch title.</summary>
    public string DetailHandsOffTitle => Labels.BoardDetailHandsOffTitle;

    /// <summary>Detail panel Hands-off help text.</summary>
    public string DetailHandsOffHelp => Labels.BoardDetailHandsOffHelp;

    /// <summary>Detail panel Notes section heading.</summary>
    public string DetailNotesTitle => Labels.BoardDetailNotes;

    /// <summary>Detail panel Notes placeholder.</summary>
    public string DetailNotesPrompt => Labels.BoardDetailNotesPrompt;

    /// <summary>Detail panel Agent section heading.</summary>
    public string DetailAgentTitle => Labels.BoardDetailAgent;

    /// <summary>Detail panel Branch label.</summary>
    public string DetailBranchLabel => Labels.BoardDetailBranch;

    /// <summary>Detail panel Open link button text.</summary>
    public string DetailOpenText => Labels.BoardDetailOpen;

    /// <summary>Inline Peek close button text.</summary>
    public string PeekCloseText => Labels.BoardPeekClose;
#pragma warning restore CA1822, MA0041

    /// <summary>Opens the right Card Detail Panel for the given card.</summary>
    /// <param name="card">The card to inspect, or null to close.</param>
    internal void SelectCard(BoardCardViewModel? card)
    {
        if (ReferenceEquals(SelectedCard, card))
        {
            return;
        }

        SelectedCard?.IsSelected = false;
        SelectedCard = card;
        SelectedCard?.IsSelected = true;
    }

    /// <summary>Closes the right Card Detail Panel.</summary>
    internal void CloseDetail() => SelectCard(card: null);

    /// <summary>Opens the inline EmbeddedTerminalPane preview for a card's Rex block or session.</summary>
    /// <param name="card">The card to peek.</param>
    internal void OpenPeek(BoardCardViewModel card)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (!card.CanPeek)
        {
            return;
        }

        PeekCard = card;
        var key = card.RexBlock ?? card.PrimarySessionId ?? card.Id;
        var name = card.HasIssue ? $"{card.IssueKey} ({key})" : card.Title;
        PeekTerminal.Open(
            new TerminalTarget
            {
                Key = key,
                Name = name,
                Kind = TerminalKind.Listed,
                SocketKind = card.RexBlock is not null ? "rex" : "tmux",
                RexBlock = card.RexBlock ?? string.Empty,
                CanAttach = true,
            },
            TerminalOpenIntent.Look);
    }

    /// <summary>Closes the inline Peek overlay.</summary>
    internal void ClosePeek() => PeekCard = null;

    /// <summary>Handles Escape on the board: closes Peek first, then Detail Panel, then inline add forms.</summary>
    /// <returns>True when Escape closed something on the board.</returns>
    internal bool HandleEscape()
    {
        if (HasPeek)
        {
            ClosePeek();
            return true;
        }

        if (HasSelectedCard)
        {
            CloseDetail();
            return true;
        }

        if (IsAddingBoard)
        {
            CancelAddBoard();
            return true;
        }

        var adding = Columns.FirstOrDefault(static c => c.IsAddingCard);
        if (adding is not null)
        {
            adding.CancelAddCard();
            return true;
        }

        return false;
    }
}
