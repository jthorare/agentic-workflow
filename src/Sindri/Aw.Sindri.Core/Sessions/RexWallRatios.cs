namespace Aw.Sindri.Core.Sessions;

/// <summary>
/// Pure split-ratio and session-naming helpers for direct horizontal Rex Wall sync (boards spec PR 12, D9/D12).
/// Matches <c lang="text">scripts/meta-launch.sh</c>: <c lang="text">PCT = round(100 * remaining / (remaining + 1))</c>,
/// producing <c lang="text">[75, 67, 50]</c> for 4 equal horizontal columns.
/// </summary>
public static class RexWallRatios
{
    /// <summary>Computes the iterative right-split percentages for <paramref name="paneCount"/> equal horizontal columns.</summary>
    /// <param name="paneCount">Total number of tmux-backed panes to tile.</param>
    /// <returns>The <c lang="text">paneCount - 1</c> split ratios in order (empty when <paramref name="paneCount"/> &lt;= 1).</returns>
    public static IReadOnlyList<int> HorizontalSplits(int paneCount)
    {
        if (paneCount <= 1)
        {
            return [];
        }

        var ratios = new int[paneCount - 1];
        for (var i = 0; i < ratios.Length; i++)
        {
            var remaining = paneCount - 1 - i;
            ratios[i] = (int)Math.Round(100.0 * remaining / (remaining + 1), MidpointRounding.AwayFromZero);
        }

        return ratios;
    }

    /// <summary>Derives the dedicated Rex Wall session name (<c lang="text">&lt;board&gt;-wall</c>) after validating <paramref name="board"/>.</summary>
    /// <param name="board">The board identifier or slug.</param>
    /// <returns>The validated session name, or null when <paramref name="board"/> is invalid or the result exceeds <see cref="RexBlockId.MaxLength"/>.</returns>
    public static string? SessionNameFor(string? board)
    {
        if (!RexBlockId.IsValid(board))
        {
            return null;
        }

        var candidate = board + "-wall";
        return RexBlockId.IsValid(candidate) ? candidate : null;
    }
}
