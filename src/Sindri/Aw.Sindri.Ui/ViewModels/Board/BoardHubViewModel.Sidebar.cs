using System.Collections.ObjectModel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The Clawban left sidebar inside Work -> Board (<see cref="BoardHubViewModel"/>, continued): Boards list, Live Agents (Rex), responsive collapse under 1200 px, and inline "+ Add board".</summary>
internal sealed partial class BoardHubViewModel
{
    private const double SidebarCollapseThreshold = 1200.0;

    private bool _viewportNarrow;
    private bool _sidebarUserHidden;
    private bool _creatingBoard;

    /// <summary>Live agents bound to cards on this board, shown under LIVE AGENTS (REX).</summary>
    public ObservableCollection<BoardAgentEntry> SidebarAgents { get; } = [];

    /// <summary>True when there is at least one live agent session in the sidebar.</summary>
    public bool HasSidebarAgents => SidebarAgents.Count > 0;

    /// <summary>True when the sidebar shows the empty live-agents sentence.</summary>
    public bool ShowsNoLiveAgents => SidebarAgents.Count == 0;

    /// <summary>True while the left sidebar is visible (auto-collapses under 1200 px).</summary>
    public bool IsSidebarVisible => !_viewportNarrow && !_sidebarUserHidden;

    /// <summary>True when the compact ComboBox board picker should show in the strip (two or more boards and the sidebar is hidden).</summary>
    public bool ShowsCompactPicker => ShowsPicker && !IsSidebarVisible;

    /// <summary>True while the inline "+ Add board" form in the sidebar is open.</summary>
    public bool IsAddingBoard
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(ShowsAddBoardButton));
        }
    }

    /// <summary>True when the "+ Add board" button is shown.</summary>
    public bool ShowsAddBoardButton => !IsAddingBoard;

    /// <summary>Draft name for the new board.</summary>
    public string NewBoardName { get; set => Set(ref field, value); } = string.Empty;

    /// <summary>Optional GitHub repo ('owner/name') for the new board.</summary>
    public string NewBoardRepo { get; set => Set(ref field, value); } = string.Empty;

    /// <summary>Inline refusal text when creating a board failed.</summary>
    public string AddBoardError
    {
        get;
        private set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(HasAddBoardError));
        }
    } = string.Empty;

    /// <summary>True when creating a board returned an error.</summary>
    public bool HasAddBoardError => AddBoardError.Length > 0;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>Sidebar Boards heading.</summary>
    public string SidebarBoardsTitle => Labels.BoardSidebarBoards;

    /// <summary>Sidebar Live Agents heading.</summary>
    public string SidebarAgentsTitle => Labels.BoardSidebarAgents;

    /// <summary>Sidebar empty live agents sentence.</summary>
    public string NoLiveAgentsText => Labels.BoardNoLiveAgents;

    /// <summary>"+ Add board" button text.</summary>
    public string AddBoardText => Labels.BoardAddBoard;

    /// <summary>New board name placeholder.</summary>
    public string NewBoardNamePrompt => Labels.BoardNewNamePrompt;

    /// <summary>New board repo placeholder.</summary>
    public string NewBoardRepoPrompt => Labels.BoardNewRepoPrompt;

    /// <summary>Create board submit button text.</summary>
    public string CreateBoardText => Labels.BoardCreateButton;
#pragma warning restore CA1822, MA0041

    /// <summary>Updates sidebar collapse state when the board viewport resizes (collapses under 1200 px).</summary>
    /// <param name="width">Available board width in DIPs.</param>
    internal void UpdateViewportWidth(double width)
    {
        if (width <= 0)
        {
            return;
        }

        var narrow = width < SidebarCollapseThreshold;
        if (narrow == _viewportNarrow)
        {
            return;
        }

        _viewportNarrow = narrow;
        Changed(nameof(IsSidebarVisible), nameof(ShowsCompactPicker));
    }

    /// <summary>Manually toggles the left sidebar when viewport width permits.</summary>
    internal void ToggleSidebar()
    {
        _sidebarUserHidden = !_sidebarUserHidden;
        Changed(nameof(IsSidebarVisible), nameof(ShowsCompactPicker));
    }

    /// <summary>Opens the inline "+ Add board" form.</summary>
    internal void BeginAddBoard()
    {
        if (_creatingBoard)
        {
            return;
        }

        AddBoardError = string.Empty;
        AddBoardNote = string.Empty;
        SelectedNewBoardProject = BoardProjectChoice.None;
        SelectedBoardKind = BoardKindChoice.Standard;
        NewBoardColumns = string.Empty;
        IsAddingBoard = true;
        _ = LoadLinearProjects(CancellationToken.None);
    }

    /// <summary>Cancels the inline "+ Add board" form.</summary>
    internal void CancelAddBoard()
    {
        NewBoardName = string.Empty;
        NewBoardRepo = string.Empty;
        SelectedNewBoardProject = BoardProjectChoice.None;
        SelectedBoardKind = BoardKindChoice.Standard;
        NewBoardColumns = string.Empty;
        AddBoardError = string.Empty;
        IsAddingBoard = false;
    }

    /// <summary>Creates a board via POST /sindri/boards and switches to it.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the board is created or failed.</returns>
    internal async Task SubmitAddBoard(CancellationToken cancellationToken)
    {
        var name = BoardText.Clean(NewBoardName);
        if (_creatingBoard || name.Length == 0 || _url is not { } url)
        {
            return;
        }

        var repo = BoardText.Clean(NewBoardRepo);
        var projectKey = SelectedNewBoardProject?.Key;
        var columns = ParsedNewBoardColumns();
        var skills = PlannedKindSkills(SelectedBoardKind, columns);
        _creatingBoard = true;
        AddBoardError = string.Empty;
        AddBoardNote = string.Empty;
        try
        {
            var created = await _api.CreateBoard(url, new CreateBoardBody(name, repo.Length > 0 ? repo : null, projectKey, Columns: columns), cancellationToken).ConfigureAwait(true);
            if (created.IsError)
            {
                AddBoardError = Labels.BoardActionFailed("create the board", created.Error);
                return;
            }

            if (created.Value.Board is { Id.Length: > 0 } row)
            {
                _board = row.Id;
                AddBoardNote = await SaveBoardKindAsync(url, row, skills, cancellationToken).ConfigureAwait(true);
            }

            CancelAddBoard();
            await Refresh(url, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _creatingBoard = false;
        }
    }

    /// <summary>Clicks a Live Agent row in the sidebar: selects its bound card and opens the detail drawer.</summary>
    /// <param name="entry">The clicked sidebar agent row.</param>
    internal void SelectAgentEntry(BoardAgentEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var card = Columns.SelectMany(static c => c.All).FirstOrDefault(c => string.Equals(c.Id, entry.CardId, StringComparison.Ordinal));
        if (card is not null)
        {
            SelectCard(card);
        }
    }

    // why: LIVE AGENTS lists a card for its seat too, and a board read that changed nothing redraws nothing
    private void ListAgentsAgain() => RebuildSidebarAgents([.. Columns.SelectMany(static c => c.All)]);

    private void Unseat(BoardCardViewModel leaving)
    {
        if (leaving.SeatSession is not null)
        {
            leaving.SeatSession = null;
            ListAgentsAgain();
        }
    }

    private void RebuildSidebarAgents(IReadOnlyList<BoardCardViewModel> cards)
    {
        var entries = new List<BoardAgentEntry>();
        foreach (var card in cards.Where(static c => !c.AgentEnded && (c.SessionCount > 0 || c.CanOpenInRex)))
        {
            var entry = SidebarAgents.FirstOrDefault(a => string.Equals(a.CardId, card.Id, StringComparison.Ordinal)) ?? new BoardAgentEntry(card.Id);
            entry.Headline = card.DisplayHeading;
            entry.RexBlock = card.RexBlock;
            entry.IsWaiting = card.IsWaiting;
            entry.IsFailed = card.IsFailed;
            entry.IsRunning = card.IsToneActive;
            entry.StatusText = card.AgentStatusText;
            entry.IsSelected = IsOpenCard(card.Id);
            entries.Add(entry);
        }

        Patch.To(SidebarAgents, entries);
        Changed(nameof(HasSidebarAgents), nameof(ShowsNoLiveAgents));
    }

    private bool IsOpenCard(string cardId) => string.Equals(cardId, SelectedCard?.Id, StringComparison.Ordinal);

    // the frame under LIVE AGENTS follows the panel, also between two board reads
    private void MarkSelectedAgent()
    {
        foreach (var entry in SidebarAgents)
        {
            entry.IsSelected = IsOpenCard(entry.CardId);
        }
    }

    private void SyncSidebarBoardSelection(int cardCount, int needsYouCount)
    {
        foreach (var choice in Boards)
        {
            var selected = string.Equals(choice.Id, _board, StringComparison.Ordinal);
            choice.IsSelected = selected;
            if (selected)
            {
                choice.CardCount = cardCount;
                choice.NeedsYouCount = needsYouCount;
            }
        }
    }
}
