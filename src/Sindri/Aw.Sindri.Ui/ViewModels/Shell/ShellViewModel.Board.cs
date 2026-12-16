using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// The Work page's board in the shell (<see cref="ShellViewModel"/>, continued; boards spec PR 4): Work hosts a Board | List switcher, G B opens Work on the board and V flips it.
/// The board reads only while Work shows it, and while it shows, the pages' scroller stands still so each column scrolls its own cards (ShellWindow fixed-page).
/// </summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The Work page's board: its switcher, columns and open-PR radar.</summary>
    public BoardHubViewModel Board { get; private set; }

    /// <summary>True while Work shows the board.</summary>
    public bool IsBoardShown => IsWork && Board.IsBoard;

    /// <summary>True on a page that pins its own head and scrolls its own rows: Projects, and Work on the board.</summary>
    public bool IsFixedPage => IsProjects || IsBoardShown;

    [MemberNotNull(nameof(Board))]
    private void InitBoard(ILauncher launcher)
    {
        Board = new BoardHubViewModel(_api, _store, launcher);
        Health.Follow(Board.Connected);
        Board.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(BoardHubViewModel.IsBoard), StringComparison.Ordinal))
            {
                BoardShownChanged();
            }
        };
        PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(IsWork), StringComparison.Ordinal))
            {
                Board.SetShown(IsBoardShown);
            }
        };
        Board.ConnectRequested += (_, _) => GoTo(PageId.Connections);   // Connect GitHub for PR Radar opens the Connections page
    }

    /// <summary>G B: Work, on the board. Nothing with the board hub's flag off.</summary>
    /// <returns>True when the board was opened.</returns>
    internal bool OpenBoard()
    {
        if (!Board.IsEnabled)
        {
            return false;
        }

        GoTo(PageId.Work);
        Board.Choose(board: true);
        return true;
    }

    // V flips Work between the board and the list. On the board the list's keys (J, K, Enter, /, Y and the Sindri / Linear switch's L) have no row to act on, so they do nothing.
    private bool BoardKeyPressed(string key, bool inSheet)
    {
        if (!IsWork || !Board.IsEnabled || inSheet)
        {
            return false;
        }

        if (string.Equals(key, "V", StringComparison.Ordinal))
        {
            Board.Toggle();
            return true;
        }

        return Board.IsBoard && IsListKey(key);
    }

    private static bool IsListKey(string key) => key switch
    {
        "J" or "K" or "Enter" or "/" or "Y" or "L" => true,
        _ => false,
    };

    private void BoardShownChanged()
    {
        Changed(nameof(IsBoardShown), nameof(IsFixedPage));
        Board.SetShown(IsBoardShown);
    }
}
