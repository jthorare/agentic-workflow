using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Board-scoped "Make Rex Wall" action (<see cref="BoardHubViewModel"/>, continued): consolidates and tiles this board's live Rex sessions directly inside native Rex.app.</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>True while a "Make Rex Wall" sync request is in flight.</summary>
    public bool IsMakingRexWall
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            Changed(nameof(MakeRexWallText), nameof(CanMakeRexWall));
        }
    }

    /// <summary>Label for the board header's Make Rex Wall button.</summary>
    public string MakeRexWallText => IsMakingRexWall ? "Opening Rex wall…" : "Make Rex Wall";

    /// <summary>True when this board has an active id and no wall sync is already in flight.</summary>
    public bool CanMakeRexWall => !IsMakingRexWall && _board is { Length: > 0 };

    /// <summary>Tiles this board's live Rex sessions into a dedicated Rex Wall session in Rex.app.</summary>
    internal async Task<bool> MakeRexWallAsync(CancellationToken cancellationToken)
    {
        if (IsMakingRexWall || _url is not { } url || _board is not { Length: > 0 } board)
        {
            return false;
        }

        IsMakingRexWall = true;
        try
        {
            var result = await _api.SyncRexWall(url, board, rebuild: false, cancellationToken).ConfigureAwait(true);
            if (result.IsError)
            {
                SyncStatusText = $"Make Rex Wall failed ({result.Error.Code}): {result.Error.Message}";
                return false;
            }

            var tiled = result.Value.TiledTargets?.Count ?? 0;
            SyncStatusText = !string.IsNullOrWhiteSpace(result.Value.WarningCode)
                ? string.Create(CultureInfo.InvariantCulture, $"{result.Value.WarningCode}: synced {tiled} pane(s) to {result.Value.SessionName}; {result.Value.WarningDetail}")
                : tiled == 0
                    ? $"No live Rex sessions found for {BoardName}."
                    : string.Create(CultureInfo.InvariantCulture, $"Opened Rex wall {result.Value.SessionName} ({tiled} {(tiled == 1 ? "pane" : "panes")}).");
            return true;
        }
        finally
        {
            IsMakingRexWall = false;
        }
    }
}
