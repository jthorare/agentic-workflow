using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.Toast;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// The Work page's board in the shell (<see cref="ShellViewModel"/>, continued; boards spec PR 4): Work hosts a Board | List switcher, G B opens Work on the board and V flips it.
/// The board reads only while Work shows it, and while it shows, the pages' scroller stands still so each column scrolls its own cards (ShellView fixed-page).
/// </summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The Work page's board: its switcher, columns and open-PR radar.</summary>
    public BoardHubViewModel Board { get; private set; }

    /// <summary>True while Work shows the board.</summary>
    public bool IsBoardShown => IsWork && Board.IsBoard;

    /// <summary>True while the board hub reads: Work shows the board or the Wall (the Wall shows the picked board's sessions, so it needs the pick, issue 5537).</summary>
    private bool IsBoardHubActive => IsWork && (Board.IsBoard || Board.IsWall);

    /// <summary>True while Work's Create button targets Linear (Work -> List -> Linear); on Board, Wall, or Sindri queue it always creates a Sindri item.</summary>
    private bool UsesLinearCreate => Board.IsList && Linear.IsLinear;

    /// <summary>The Work header Create button's label ("New issue" only on Work -> List -> Linear; otherwise "Create item").</summary>
    public string WorkCreateText => UsesLinearCreate ? Linear.CreateText : Labels.Action("CreateItem");

    /// <summary>True when the Work header Create button is enabled.</summary>
    public bool CanWorkCreate => !UsesLinearCreate || Linear.CanCreate;

    /// <summary>Tooltip for the Work header Create button when disabled on Linear; null otherwise.</summary>
    public string? WorkCreateTip => UsesLinearCreate ? Linear.CreateTip : null;

    [MemberNotNull(nameof(Board), nameof(Wall))]
    private void InitBoard(WindowPorts ports)
    {
        Board = new BoardHubViewModel(_api, _store, ports.Launcher, ports.Terminal, _clock);
        InitWall(ports);
        Health.Follow(Board.Connected);
        Board.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(BoardHubViewModel.IsBoard), StringComparison.Ordinal))
            {
                BoardShownChanged();
            }
            else if (string.Equals(e.PropertyName, nameof(BoardHubViewModel.IsEnabled), StringComparison.Ordinal))
            {
                Reattend();   // the tray's "Add card" follows the board's switch
            }
        };
        PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(IsWork), StringComparison.Ordinal))
            {
                Board.SetShown(IsBoardHubActive);
            }
        };
        Board.LinkedCardGone += (_, _) => ShowToast(new ToastMessage(Labels.BoardCardGone));
        Board.HeadOf = Reviews.HeadOf;
        Board.ReviewRequested += (_, e) => OpenCardReview(e);
        Board.ConnectRequested += (_, _) => GoTo(PageId.Connections);   // Connect GitHub for PR Radar opens the Connections page
        Board.WorkflowRunRequested += (_, e) => Navigate(new DeepLink(DeepLinkKind.WorkflowRun, e.RunId));   // Card detail "Open run" jumps to workflow-run/<runId>
    }

    /// <summary>G B: Work, on the board. Nothing with the board hub's flag off.</summary>
    /// <returns>True when the board was opened.</returns>
    internal bool OpenBoard()
    {
        if (!Board.IsEnabled)
        {
            return false;
        }

        Board.Choose(board: true);   // pick Board before navigating so Work never transiently enters List/Linear
        GoTo(PageId.Work);
        return true;
    }

    // The menu bar's "Add card" (issue 6105). Nothing with the board hub's flag off.
    private void OpenBoardAddCard()
    {
        if (OpenBoard())
        {
            Board.BeginAddCardFromMenu();
        }
    }

    // A banner's click. The board may not be read yet (the app was just started); the hub opens the card once it is.
    private void OpenLinkedCard(string board, string card)
    {
        if (OpenBoard())
        {
            Board.OpenLinked(board, card);
        }
        else
        {
            ShowToast(new ToastMessage(Labels.BoardCardGone));
        }
    }

    // the open board's repo, asked when the palette opens: the board's own view model is made after the palette
    private string? HeldBoardRepo() => Board.Repo;

    // The palette's cards (issue 6445): the ones the board has read, those its filter hides too.
    private List<BoardCardViewModel> HeldCards() => [.. Board.Columns.SelectMany(static column => column.All)];

    private string? CardBoard() => Board.IsEnabled && Board.HasBoard && Board.Columns.Count > 0 ? Board.BoardName : null;

    // The palette's "Add a card", sent from a form of its own so a draft in the column's form keeps its words and its agent.
    private async Task AddPaletteCard(string title)
    {
        if (!OpenBoard() || Board.Columns.Count == 0)
        {
            return;
        }

        var sent = new BoardColumnViewModel(Board.Columns[0].Key) { NewCardTitle = title };
        await Board.SubmitAddCard(sent, CancellationToken.None).ConfigureAwait(true);

        if (sent.NewCardTitle.Length > 0 && Board.Columns.Count > 0)
        {
            KeepRefused(sent, Board.Columns[0]);
        }
    }

    // why: a refused card's title must not be lost: it goes to the column's form when that one is free, and is named under a draft when not
    private void KeepRefused(BoardColumnViewModel sent, BoardColumnViewModel column)
    {
        if (column.IsAddingCard)
        {
            // why: a stored card whose notes failed is on the board: only its notes are missing
            column.AddProblem = sent.Unfinished is { } stored
                ? Labels.PaletteCardAddedWithoutNotes(stored.Title, sent.AddProblem)
                : Labels.PaletteCardNotAdded(sent.NewCardTitle, sent.AddProblem.Length > 0 ? sent.AddProblem : Board.FailedText);
            return;
        }

        column.BeginAddCard();
        (column.NewCardTitle, column.AddProblem, column.Unfinished) = (sent.NewCardTitle, sent.AddProblem, sent.Unfinished);
    }

    private void OpenHeldCard(BoardCardViewModel card)
    {
        if (OpenBoard())
        {
            Board.SelectCard(card);
        }
    }

    // V flips Work between the board and the list (outside a sheet). On the board the list's keys (J, K, Enter, /, Y and the Sindri / Linear switch's L)
    // have no row to act on, so they are swallowed even when focus is in a side sheet (so / never opens the hidden Queue filter and L never flips the hidden Linear switch).
    private bool BoardKeyPressed(string key, bool inSheet)
    {
        if (!IsWork)
        {
            return false;
        }

        if (!inSheet && Board.IsEnabled && string.Equals(key, "V", StringComparison.Ordinal))
        {
            Board.Toggle();
            return true;
        }

        return (Board.IsBoard || Board.IsWall) && IsListKey(key);
    }

    private static bool IsListKey(string key) => key switch
    {
        "J" or "K" or "Enter" or "/" or "Y" or "L" => true,
        _ => false,
    };

    private void BoardShownChanged()
    {
        Changed(nameof(IsBoardShown), nameof(IsFixedPage), nameof(WorkCreateText), nameof(CanWorkCreate), nameof(WorkCreateTip));
        Board.SetShown(IsBoardHubActive);
        Linear.SetShown(IsWork && Board.IsList);
    }
}
