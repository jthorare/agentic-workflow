using System.Diagnostics.CodeAnalysis;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Services;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.Wall;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// The Work page's Multi-Pane Live Wall in the shell (<see cref="ShellViewModel"/>, continued; boards spec PR 12):
/// G L opens Work -&gt; Wall (keeping G U on Setup), feeds live sessions from `/sindri/agents` into up to 12 simultaneous live panes,
/// and fixes the shell page scroller while Wall is shown.
/// </summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The Work page's Live Wall view model (Grid 2x4 + Columns).</summary>
    public LiveWallViewModel Wall { get; private set; }

    /// <summary>True while Work shows the Live Wall.</summary>
    public bool IsWallShown => IsWork && Board.IsWall;

    private CancellationTokenSource? _wallRefresh;

    [MemberNotNull(nameof(Wall))]
    private void InitWall(WindowPorts ports)
    {
        Wall = new LiveWallViewModel(_api, new WallLayoutStore(_store), _clock, ports.Terminal, () => Board.CurrentBoardId());
        Health.FollowOnBeat(RefreshWallSessions);   // why: a list refused right after a restart may be followed by no event
        Board.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(BoardHubViewModel.IsWall), StringComparison.Ordinal))
            {
                WallShownChanged();
            }
            else if ((string.Equals(e.PropertyName, nameof(BoardHubViewModel.SelectedBoard), StringComparison.Ordinal) || string.Equals(e.PropertyName, nameof(BoardHubViewModel.IsReading), StringComparison.Ordinal)) && IsWallShown && Health.ApiUrl() is { } url)
            {
                // why: the Wall shows only the picked board's sessions, so picking another board reads them again.
                StartWallRefresh(url);
            }
        };
        PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(IsWork), StringComparison.Ordinal))
            {
                Wall.SetShown(IsWallShown);
                if (IsWallShown && Health.ApiUrl() is { } url)
                {
                    StartWallRefresh(url);
                }
            }
        };
    }

    /// <summary>G L: Work, on the Live Wall. Nothing when `UiPreferences.WallViewEnabled` is false.</summary>
    internal bool OpenWall()
    {
        if (!Board.IsWallEnabled)
        {
            return false;
        }

        Board.ChooseWall();
        GoTo(PageId.Work);
        return true;
    }

    private void WallShownChanged()
    {
        Changed(nameof(IsWallShown), nameof(IsFixedPage), nameof(WorkCreateText), nameof(CanWorkCreate), nameof(WorkCreateTip));
        Wall.SetShown(IsWallShown);
        Linear.SetShown(IsWork && Board.IsList);
        if (IsWallShown && Health.ApiUrl() is { } url)
        {
            StartWallRefresh(url);
        }
        else
        {
            _wallRefresh?.Cancel();
        }
    }

    // why: one read at a time; a newer pick or leaving the Wall cancels the older read so a slow answer for another board never lands.
    private void StartWallRefresh(Uri api)
    {
        _wallRefresh?.Cancel();
        _wallRefresh?.Dispose();
        var read = new CancellationTokenSource();
        _wallRefresh = read;
        _ = RefreshWallSessions(api, read.Token);
    }

    private async Task RefreshWallSessions(Uri api, CancellationToken cancellationToken)
    {
        if (!IsWallShown)
        {
            return;
        }

        var board = Board.CurrentBoardId();
        if (board is null && Board.IsReading)
        {
            return;   // why: the boards aren't read yet and the Wall would flash every session before the pick; the pick or the end of the read asks again.
        }

        // why: with no board picked (none exist, or the read failed) the Wall shows every live session, as it did before boards.
        Result<SessionList> read;
        try
        {
            read = await _api.Sessions(api, new SessionQuery(Board: board), cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;   // why: a newer pick or leaving the Wall cancelled this read.
        }

        // why: a read made for the board before, on the beat, is not cancelled by the pick and may answer after the new board's
        if (!read.IsError && !cancellationToken.IsCancellationRequested && string.Equals(board, Board.CurrentBoardId(), StringComparison.Ordinal))
        {
            Wall.SyncSessions(read.Value.Sessions, api, read.Value.Counts.Live);
        }
    }
}
