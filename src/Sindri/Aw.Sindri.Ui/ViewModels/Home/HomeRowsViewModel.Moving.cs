namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>
/// What Moving says and shows (<see cref="HomeRowsViewModel"/>, continued; home spec §6.2): folded, its head names what moves; open, it shows up to 8 lines,
/// oldest start first, then one line that opens Agents. The row with the keyboard focus shows past the cap too.
/// </summary>
internal sealed partial class HomeRowsViewModel
{
    private const int MovingCap = 8;

    private HomeRowItem? _showAll;

    /// <summary>Raised when the person asks for the lines Moving does not show: they are on the Agents page.</summary>
    internal event EventHandler? AgentsRequested;

    /// <summary>Asks for the Agents page.</summary>
    internal void OpenAgents() => AgentsRequested?.Invoke(this, EventArgs.Empty);

    private static string? MovingSummary(List<HomeRowItem> lines)
    {
        if (lines.Count == 0)
        {
            return null;
        }

        var agents = lines.Count(static r => string.Equals(r.Row.WaitsOn, "agent", StringComparison.Ordinal));
        var runs = lines.Count(static r => string.Equals(r.Row.WaitsOn, "CI", StringComparison.Ordinal));
        return Labels.HomeMovingSummary(agents, runs, lines.Count - agents - runs);
    }

    // The head counts every line; the list holds the ones that show.
    private List<HomeRowItem> MovingLines(List<HomeRowItem> moving)
    {
        List<HomeRowItem> lines = [.. moving.OrderBy(static r => r.Row.Since).ThenBy(static r => r.Key, StringComparer.Ordinal)];
        _moving.Say(MovingSummary(lines), lines.Count);
        if (lines.Count <= MovingCap)
        {
            return lines;
        }

        List<HomeRowItem> shown = [.. lines.Where((row, at) => at < MovingCap || ReferenceEquals(row, Held))];
        if (shown.Count < lines.Count)
        {
            shown.Add(ShowAll(lines.Count));
        }

        return shown;
    }

    // One object for the line, so a read changes its words and keeps its control and the focus on it.
    private HomeRowItem ShowAll(int total)
    {
        var fresh = HomeRowItem.ShowAll(Labels.HomeShowAllInAgents(total));
        if (_showAll is null)
        {
            _showAll = fresh;
        }
        else
        {
            _showAll.Take(fresh);
        }

        return _showAll;
    }
}
