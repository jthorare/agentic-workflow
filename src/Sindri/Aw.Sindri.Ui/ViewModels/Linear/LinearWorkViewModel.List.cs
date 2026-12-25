using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Sindri.Ui.Api.Linear;
using Aw.Sindri.Ui.ViewModels.Queue;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>The list (<see cref="LinearWorkViewModel"/>, continued): both groups read with the filters, the lookups the filter bar offers, Show more, and the states of the last read.</summary>
internal sealed partial class LinearWorkViewModel
{
    private int _reads;
    private LinearIssueList? _list;   // the latest "mine" answer: it carries the feed, the viewer and whether Linear is connected
    private string? _mineNext;
    private string? _teamsNext;
    private DateTimeOffset? _lastGood;

    /// <summary>True until the first answer (skeleton rows once, never on a refresh).</summary>
    public bool IsLoading { get; private set => Set(ref field, value); } = true;

    /// <summary>Assigned to you: open, by priority then last updated.</summary>
    public LinearGroupViewModel Mine { get; }

    /// <summary>Your teams: the profile teams' open issues not assigned to you.</summary>
    public LinearGroupViewModel Teams { get; }

    /// <summary>The two groups in order.</summary>
    public ObservableCollection<LinearGroupViewModel> Groups { get; }

    /// <summary>The seven drop-downs, in the bar's order.</summary>
    public ObservableCollection<LinearFilterViewModel> Filters { get; }

    /// <summary>A filter by key.</summary>
    /// <param name="key">team, project, cycle, state, assignee, priority or label.</param>
    /// <returns>The filter.</returns>
    internal LinearFilterViewModel Filter(string key) => Filters.First(f => string.Equals(f.Key, key, StringComparison.Ordinal));

    /// <summary>True when any filter is on.</summary>
    public bool HasFilters => Filters.Any(f => f.Value is not null);

    /// <summary>True when a group has another page.</summary>
    public bool HasMore => _mineNext is not null || _teamsNext is not null;

    /// <summary>True when no Linear source is set up: the Connect Linear card replaces the list.</summary>
    public bool ShowsConnect => _list is { Connected: false };

    /// <summary>True while the viewer step has not run and nothing is assigned yet.</summary>
    public bool ShowsFinding => _list is { Connected: true, Viewer: null } && Mine.Rows.Count == 0;

    /// <summary>True when filters are on and nothing matches.</summary>
    public bool ShowsNoMatch => _list is { Connected: true, Viewer: not null } && !IsLoading && !ListFailed && HasFilters && Mine.Rows.Count == 0 && Teams.Rows.Count == 0;

    /// <summary>"Updating issues… 412 of 1,000" while the feed re-reads; empty otherwise.</summary>
    public string UpdatingText => _list is { } list && string.Equals(list.Feed.State, "rereading", StringComparison.Ordinal) ? Labels.LinearUpdating(list.Feed.Reread) : string.Empty;

    /// <summary>"Linear sync failing since 22:05 (SND-LINEAR-010)" while the feed fails; empty otherwise.</summary>
    public string FeedText => _list is { } list && string.Equals(list.Feed.State, "failing", StringComparison.Ordinal)
        ? Labels.LinearFeedFailing(list.Feed.LastSyncedAt is { } at ? Clock(at) : string.Empty, list.Feed.Code ?? string.Empty)
        : string.Empty;

    /// <summary>True when nothing answered the last read (SND-UI-001, SND-UI-002); a refusal from a Sindri that answers is never this. The rows shown are the last good ones.</summary>
    public bool IsSindriDown { get; private set => Set(ref field, value); }

    /// <summary>True when the running Sindri answers but has no Linear routes (an older build than the app).</summary>
    public bool IsSindriOlder { get; private set => Set(ref field, value); }

    /// <summary>The line for that: the running Sindri is older and needs a restart.</summary>
    public string OlderText => IsSindriOlder ? Labels.LinearSindriOlder : string.Empty;

    /// <summary>"as of 10:05" while Sindri is not answering and rows are shown; empty otherwise.</summary>
    public string AsOfText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Focus should move to a row (Show more: the first new one).</summary>
    internal event EventHandler<FocusRequestedEventArgs>? FocusRequested;

    /// <summary>The Connect Linear button was pressed: the shell opens the Connections page.</summary>
    internal event EventHandler? ConnectRequested;

    /// <summary>A row or a strip row asked for its issue: the shell opens its sheet.</summary>
    internal event EventHandler<LinearIssueRequestedEventArgs>? IssueRequested;

    /// <summary>Asks the shell to open Settings, where the key and the teams are set.</summary>
    internal void RequestConnect() => ConnectRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Asks the shell to open an issue's sheet.</summary>
    /// <param name="key">The issue key.</param>
    internal void RequestIssue(string key) => IssueRequested?.Invoke(this, new LinearIssueRequestedEventArgs(key));

    /// <summary>Turns every filter off and reads again, once.</summary>
    internal void ClearFilters()
    {
        foreach (var filter in Filters)
        {
            filter.Reset();
        }

        OnChanged(nameof(HasFilters));
        _selectWhenShown = null;
        Reload();
    }

    /// <summary>Loads the next page of the first group that has one, after its rows, and moves focus to the first new row.</summary>
    /// <param name="mayFocus">Asked when the rows arrive: false when the person has gone elsewhere since the press.</param>
    /// <returns>A task that completes when the rows are added.</returns>
    internal Task ShowMore(Func<bool>? mayFocus = null) => ShowMore(Query("mine", after: null), again: true, mayFocus);

    // One press. A full read that overtakes its page brings a newer list: the press stands for that list's next page, once.
    private async Task ShowMore(LinearIssueQuery pressedOn, bool again, Func<bool>? mayFocus)
    {
        if (!await PressStands(pressedOn).ConfigureAwait(true) || _url is not { } url || NextPage() is not var (mine, cursor))
        {
            return;
        }

        var read = _reads;   // a full read that starts meanwhile has the newer answer
        var token = _shown?.Token ?? CancellationToken.None;
        var page = await _api.LinearIssues(url, Query(mine ? "mine" : "teams", cursor), token).ConfigureAwait(true);
        if (read != _reads)
        {
            await (again ? OnceMore(pressedOn, mayFocus) : Task.CompletedTask).ConfigureAwait(true);
            return;
        }

        if (page.IsError)
        {
            Unanswered(page.Error, more: true);
            return;
        }

        Added(mine, page.Value, mayFocus);
    }

    // Nothing to do once the page was left: nobody looks at the list then.
    private Task OnceMore(LinearIssueQuery pressedOn, Func<bool>? mayFocus) => IsActive && IsLinear ? ShowMore(pressedOn, again: false, mayFocus) : Task.CompletedTask;

    // The group whose next page "Show more" loads: Assigned to you first, then Your teams; null when neither has one.
    private (bool Mine, string Cursor)? NextPage() =>
        _mineNext is { } mine ? (true, mine) : _teamsNext is { } teams ? (false, teams) : null;

    private void Added(bool mine, LinearIssueList page, Func<bool>? mayFocus)
    {
        var added = page.Rows.Select(Row).ToList();
        var group = mine ? Mine : Teams;
        group.Append(added, page.Total);
        EnrichStrip();   // the page can hold an issue the card shows
        (_mineNext, _teamsNext) = mine ? (page.Next, _teamsNext) : (_mineNext, page.Next);
        OnChanged(nameof(HasMore));
        if (_onlyMoreFailed)
        {
            ClearReadProblem();
            OnChanged(nameof(ShowsNoMatch));
            Notify();
        }

        if (mayFocus?.Invoke() ?? true)
        {
            FocusAdded(group, added);
        }
    }

    private void FocusAdded(LinearGroupViewModel group, List<LinearIssueRowViewModel> added)
    {
        if (added.Find(group.ShownRows.Contains) is { } drawn)   // the card may show the first new ones, or all of them
        {
            FocusRequested?.Invoke(this, new FocusRequestedEventArgs(drawn.Key, onlyIfLost: false));
        }
        else if (!HasMore && added.Count > 0)
        {
            // the button goes with the last page: the card's row of the first new issue takes the focus, and the page stays
            FocusRequested?.Invoke(this, new FocusRequestedEventArgs(added[0].Key, onlyIfLost: false, keepPlace: true));
        }
    }

    private void OnFilterPicked(object? sender, EventArgs e)
    {
        OnChanged(nameof(HasFilters));
        _selectWhenShown = null;   // the person chose what the list shows: a created issue is no longer owed a place in it
        Reload();
    }

    // A filter changed: read both groups again from the first page; the rows stay until the answer. Their next pages were the old filter's, so there is no
    // "Show more" until a read with the new one answers.
    private void Reload()
    {
        if (IsLinear && IsActive && _url is { } url)
        {
            (_mineNext, _teamsNext) = (null, null);
            OnChanged(nameof(HasMore));
            Reading = Observed(ReadList(url, _shown?.Token ?? CancellationToken.None, keepLoaded: false));
        }
    }

    // Both groups from one pair of answers; the rows already shown are updated in place.
    private void Show(LinearIssueList mine, LinearIssueList teams)
    {
        _list = mine;
        _lastGood = _clock.GetUtcNow();
        ClearReadProblem();
        var kept = new Dictionary<string, LinearIssueRowViewModel>(StringComparer.Ordinal);
        var mineRows = mine.Rows.Select(r => Row(r, kept)).ToList();
        var teamRows = teams.Rows.Select(r => Row(r, kept)).ToList();
        _rows.Clear();
        foreach (var (key, row) in kept)
        {
            _rows[key] = row;
        }

        Mine.Show(mineRows, mine.Total, MineEmpty(mine));
        Teams.Show(teamRows, teams.Total, string.Empty);
        EnrichStrip();
        KeepSelection();
        if (!SelectPending())
        {
            Missed();
        }
        (_mineNext, _teamsNext) = (mine.Next, teams.Next);
        ListEachOnce();   // a first answer can turn Connect Linear off, and the card's issues with it
        foreach (var row in mine.Rows.Concat(teams.Rows))
        {
            OfferFrom(row);
        }

        IsLoading = false;
        foreach (var name in _derived)
        {
            OnChanged(name);
        }
    }

    // The line under the first group while it has no row: finding the viewer, or nothing in the active scope; with filters on, the box says it.
    private string MineEmpty(LinearIssueList mine) =>
        !mine.Connected ? string.Empty : mine.Viewer is null ? Labels.LinearFinding : HasFilters ? string.Empty : Labels.LinearScopeEmpty(ActiveScope);

    private LinearIssueRowViewModel Row(LinearIssueRow served) => Row(served, _rows);

    private LinearIssueRowViewModel Row(LinearIssueRow served, Dictionary<string, LinearIssueRowViewModel> into)
    {
        if (_rows.TryGetValue(served.Key, out var shown))
        {
            shown.Update(served);
        }
        else
        {
            shown = new LinearIssueRowViewModel(served);
        }

        into[served.Key] = shown;
        return shown;
    }

    private string Clock(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, _clock.LocalTimeZone).ToString("HH:mm", CultureInfo.InvariantCulture);
}
