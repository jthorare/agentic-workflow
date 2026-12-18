using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Services;

/// <summary>
/// Persists the Multi-Pane Live Wall layout preference (`Grid (2x4)` vs `Columns`) and rollback flag (`WallViewEnabled`)
/// via <see cref="Preferences"/>, and computes responsive tiled grid column counts for viewport width (boards spec PR 12).
/// </summary>
internal sealed class WallLayoutStore(Preferences preferences)
{
    /// <summary>Minimum width of one live Wall pane card (340 px per boards spec PR 12).</summary>
    internal const double MinPaneWidth = 340;

    /// <summary>Minimum height of one live Wall pane header (32 px per boards spec PR 12).</summary>
    internal const double MinHeaderHeight = 32;

    /// <summary>Loads the persisted Wall layout mode (`grid` or `columns`) and rollback flag.</summary>
    internal async Task<(bool Enabled, string Mode)> Load(CancellationToken cancellationToken)
    {
        try
        {
            var stored = await preferences.Load(cancellationToken).ConfigureAwait(true);
            return (stored.WallViewEnabled, stored.WallDisplayMode);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (true, UiPreferences.WallModeGrid);
        }
    }

    /// <summary>Persists the selected Wall display mode (`grid` or `columns`).</summary>
    internal Task SaveMode(string mode)
    {
        var clamped = string.Equals(mode, UiPreferences.WallModeColumns, StringComparison.Ordinal)
            ? UiPreferences.WallModeColumns
            : UiPreferences.WallModeGrid;
        return preferences.Update(p => p with { WallDisplayMode = clamped });
    }

    /// <summary>
    /// Computes the responsive column count for `Grid (2x4)` mode:
    /// 4 columns on ultrawide/wide (&gt;= 1440 px, yielding 2 rows x 4 cols for 8 simultaneous live panes),
    /// 3 columns on wide (&gt;= 1060 px, 3x2), 2 columns on narrow (&gt;= 680 px), and 1 column below 680 px.
    /// </summary>
    internal static int GridColumnsForWidth(double width) => width switch
    {
        >= 1440 => 4,
        >= 1060 => 3,
        >= 680 => 2,
        _ => 1,
    };
}
