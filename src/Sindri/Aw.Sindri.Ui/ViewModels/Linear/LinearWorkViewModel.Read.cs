using System.Globalization;
using Aw.Sindri.Ui.Api.Linear;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>The full read of both groups (<see cref="LinearWorkViewModel"/>, continued): its query, and what a "Show more" waits for.</summary>
internal sealed partial class LinearWorkViewModel
{
    private Task<bool> _listRead = Task.FromResult(false);   // the newest full read: done when its rows, or its failure, are on the page

    // The most rows a refresh asks for per group, so it keeps what "Show more" loaded without growing without bound.
    private const int RefreshCap = 200;

    private LinearIssueQuery Query(string group, string? after, int limit = PageSize) => new(
        group,
        Team: Filter("team").Value,
        Project: Filter("project").Value,
        Cycle: Filter("cycle").Value,
        State: Filter("state").Value,
        Assignee: Filter("assignee").Value,
        Priority: int.TryParse(Filter("priority").Value, NumberStyles.None, CultureInfo.InvariantCulture, out var priority) ? priority : null,
        Label: Filter("label").Value,
        After: after,
        Limit: limit,
        Scope: ActiveScope);

    // A refresh asks for as many rows as the group shows (up to the cap), so an event never folds "Show more" back to the first page and the cursor stays right;
    // a filter change starts from the first page.
    private async Task ReadList(Uri url, CancellationToken cancellationToken, bool keepLoaded = true)
    {
        var rows = ReadRows(url, keepLoaded, cancellationToken);
        _listRead = rows;
        if (await rows.ConfigureAwait(true))
        {
            await Lookups(url, cancellationToken).ConfigureAwait(true);
        }
    }

    // Both groups' first pages. True when they are on the page; false when they failed or a newer read replaced this one.
    private async Task<bool> ReadRows(Uri url, bool keepLoaded, CancellationToken cancellationToken)
    {
        var read = ++_reads;
        var mineRead = _api.LinearIssues(url, Query("mine", after: null, Loaded(Mine, keepLoaded)), cancellationToken);
        var teamsRead = _api.LinearIssues(url, Query("teams", after: null, Loaded(Teams, keepLoaded)), cancellationToken);
        var (mine, teams) = (await mineRead.ConfigureAwait(true), await teamsRead.ConfigureAwait(true));
        if (read != _reads)
        {
            return false;   // a newer read was asked for since, or Work was left: its answer is the one to show
        }

        if (mine.IsError || teams.IsError)
        {
            Unanswered(mine.IsError ? mine.Error : teams.Error);
            Missed();
            return false;
        }

        Show(mine.Value, teams.Value);
        return true;
    }

    // A "Show more" waits for a list read on its way: its rows replace the ones the press was made under. False when the filters changed since the
    // press: that list is another one, and nobody asked for its second page.
    private async Task<bool> PressStands(LinearIssueQuery pressedOn)
    {
        while (!_listRead.IsCompleted)
        {
            _ = await _listRead.ConfigureAwait(true);
        }

        return Query("mine", after: null) == pressedOn;
    }

    private static int Loaded(LinearGroupViewModel group, bool keep) => keep ? Math.Clamp(group.Rows.Count, PageSize, RefreshCap) : PageSize;
}
