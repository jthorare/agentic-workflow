using System.Diagnostics.CodeAnalysis;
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

    [MemberNotNull(nameof(Wall))]
    private void InitWall(WindowPorts ports)
    {
        Wall = new LiveWallViewModel(_api, new WallLayoutStore(_store), _clock, ports.Terminal, () => Board.CurrentBoardId());
        Health.Follow(RefreshWallSessions);
        Board.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(BoardHubViewModel.IsWall), StringComparison.Ordinal))
            {
                WallShownChanged();
            }
        };
        PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(IsWork), StringComparison.Ordinal))
            {
                Wall.SetShown(IsWallShown);
                if (IsWallShown && Health.ApiUrl() is { } url)
                {
                    _ = RefreshWallSessions(url, CancellationToken.None);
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
            _ = RefreshWallSessions(url, CancellationToken.None);
        }
    }

    private async Task RefreshWallSessions(Uri api, CancellationToken cancellationToken)
    {
        if (!IsWallShown)
        {
            return;
        }

        var read = await _api.Sessions(api, new SessionQuery(), cancellationToken).ConfigureAwait(true);
        if (!read.IsError)
        {
            Wall.SyncSessions(read.Value.Sessions, api);
        }
    }
}
