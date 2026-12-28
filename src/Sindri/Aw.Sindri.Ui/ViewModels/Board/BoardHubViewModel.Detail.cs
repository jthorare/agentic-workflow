using System.Collections.ObjectModel;
using System.ComponentModel;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The right Card Detail Panel and inline terminal Peek overlay (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    private const int PeekDefaultCols = 120;
    private const int PeekDefaultRows = 24;

    private CancellationTokenSource? _peekSessionEnds;
    private TerminalSession? _peekSession;

    /// <summary>Draws a terminal picture into the inline Peek pane, or clears it with null, when wired by the view.</summary>
    internal Action<TerminalGrid?>? DrawPeekFrame { get; set; }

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

            field?.PropertyChanged -= OnSelectedNote;
            Set(ref field, value);
            value?.PropertyChanged += OnSelectedNote;
            Changed(nameof(HasSelectedCard), nameof(HasDetailChat), nameof(ShowDetailChat), nameof(ShowDetailProperties), nameof(DetailChatStatusText), nameof(HasDetailChatStatus));
            FollowDecision();
            LoadLastMessage();
        }
    }

    // why: the rail shows one reason, so it steps back when the open card gets a note of a newer press, and returns when the note goes
    private void OnSelectedNote(object? sender, PropertyChangedEventArgs change)
    {
        if (string.Equals(change.PropertyName, nameof(BoardCardViewModel.HasNote), StringComparison.Ordinal))
        {
            RailChanged();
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
    public string PeekTitle => PeekCard is not { } card ? string.Empty : card.DisplayHeading;

    /// <summary>View model backing the inline EmbeddedTerminalPane when peeking a card's session.</summary>
    public TerminalViewViewModel PeekTerminal { get; } = new(TimeProvider.System, OperatingSystem.IsMacOS());

    /// <summary>Compact inline status bar text for the Peek pane (always visible inside the 240 px overlay).</summary>
    public string PeekStatusText =>
        PeekCard is null ? string.Empty
        : PeekTerminal is { HasCard: true, CardBody.Length: > 0 } ? PeekTerminal.CardBody
        : PeekTerminal is { HasBanner: true, EndedText.Length: > 0 } ? PeekTerminal.EndedText
        : PeekTerminal.State switch
        {
            TerminalState.Attached => "Live terminal stream connected",
            TerminalState.Connecting => "Connecting to live terminal stream…",
            TerminalState.Reconnecting => "Reconnecting terminal stream…",
            TerminalState.Starting => "Starting agent terminal…",
            TerminalState.CantReachSindri => "Cannot reach Sindri terminal stream.",
            TerminalState.TakenOver => "Terminal opened in another view.",
            TerminalState.CantAttach => "Live terminal stream unavailable — use Open in Rex to attach.",
            TerminalState.Gone => "Terminal session ended or gone.",
            TerminalState.CantTell => "Sindri can't tell yet. Trying again…",
            TerminalState.Ended => "Agent exited; terminal session ended.",
            _ => string.Empty,
        };

    /// <summary>True when the Peek status strip has text to show.</summary>
    public bool HasPeekStatus => PeekStatusText.Length > 0;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>Priority choices for the Detail Panel Priority picker.</summary>
    public IReadOnlyList<string> PriorityChoices => BoardCardViewModel.PriorityChoices;

    /// <summary>Detail panel close button accessible name.</summary>
    public string DetailCloseName => Labels.BoardDetailClose;

    /// <summary>Detail panel Title label.</summary>
    public string DetailTitleLabel => Labels.BoardDetailTitle;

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

    /// <summary>Opens the right Card Detail Panel for the given card, auto-connecting its live chat when a session is running or waiting.</summary>
    /// <param name="card">The card to inspect, or null to close.</param>
    internal void SelectCard(BoardCardViewModel? card)
    {
        if (ReferenceEquals(SelectedCard, card))
        {
            if (card is not null)
            {
                SyncDetailChat(card);
            }

            return;
        }

        if (card is not null)
        {
            (_linked, KeysFor) = (null, null);
            CloseSettings();
        }

        _showDetailProperties = false;
        if (SelectedCard is { } leaving)
        {
            _ = SaveDetails(leaving, CancellationToken.None);
            Unseat(leaving);
        }

        SelectedCard?.IsSelected = false;
        SelectedCard?.StartResult = string.Empty;
        if (SelectedCard is { } left && !ReferenceEquals(left, card))
        {
            ForgetStart(left);
        }

        SelectedCard = card;
        SelectedCard?.IsSelected = true;
        MarkSelectedAgent();
        SyncDetailChat(card);
        ClearIssueDraft();
        ClearPrDraft();
        _ = LoadReplies(CancellationToken.None);
    }

    /// <summary>Closes the right Card Detail Panel and stops any active side-rail chat stream.</summary>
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

        StopPeekSession();
        PeekCard = card;
        var canStream = CanStreamPeek(card);
        PeekTerminal.Open(BuildPeekTarget(card, canStream), TerminalOpenIntent.Look);
        DrawLastPicture(PeekTerminal, canStream ? card.RunningSessionId : null, DrawPeekFrame);
        if (canStream)
        {
            StartPeekSession(card);
        }

        Changed(nameof(PeekStatusText), nameof(HasPeekStatus));
    }

    private bool CanStreamPeek(BoardCardViewModel card) =>
        _connector is not null && _url is not null && !string.IsNullOrWhiteSpace(card.RunningSessionId);

    private static TerminalTarget BuildPeekTarget(BoardCardViewModel card, bool canStream)
    {
        var key = card.RunningSessionId ?? card.RexBlock ?? card.Id;
        var reason = canStream ? string.Empty
            : card.RexBlock is { Length: > 0 } block ? $"Rex block {block} has no tmux terminal stream — use Open in Rex to focus it."
            : "Live terminal stream unavailable — use Open in Rex to attach.";
        return new TerminalTarget
        {
            Key = key,
            Name = card.DisplayHeading,
            Kind = TerminalKind.Listed,
            SocketKind = card.RunningSessionId is not null ? "tmux" : "rex",
            RexBlock = card.RexBlock ?? string.Empty,
            CanAttach = canStream,
            CantAttachReason = reason,
        };
    }

    /// <summary>Closes the inline Peek overlay and stops any active stream.</summary>
    internal void ClosePeek()
    {
        if (PeekCard is null)
        {
            StopPeekSession();
            return;
        }

        PeekCard = null;
        StopPeekSession();
        PeekTerminal.Detach();
        Changed(nameof(PeekStatusText), nameof(HasPeekStatus));
    }

    private void WirePeekTerminal()
    {
        PeekTerminal.CloseRequested += (_, _) => ClosePeek();
        PeekTerminal.SocketRequested += (_, _) =>
        {
            if (PeekCard is not null)
            {
                DialPeek();
            }
        };
        PeekTerminal.PropertyChanged += (_, _) => Changed(nameof(PeekStatusText), nameof(HasPeekStatus));
    }

    /// <summary>Scrolls the inline Peek terminal pane by a mouse wheel or trackpad line delta.</summary>
    internal Task<bool> ScrollPeekWheel(int lines, int col, int row) =>
        _peekSession is { } session
            ? session.ScrollWheel(lines, col, row, CancellationToken.None)
            : Task.FromResult(false);

    private void ClearPeekSession(TerminalSession session)
    {
        if (ReferenceEquals(_peekSession, session))
        {
            _peekSession = null;
        }
    }

    private void StopPeekSession()
    {
        _peekSession = null;
        _peekSessionEnds?.Cancel();
        _peekSessionEnds?.Dispose();
        _peekSessionEnds = null;
    }
}
