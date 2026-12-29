using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.ViewModels.Home;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// Home as rows in the shell (<see cref="ShellViewModel"/>, continued; home spec §7.1, U1): one ranked list in place of Home's panels while the
/// preference asks for it (Settings' "Home as rows"). It scrolls itself, so it sits beside the pages' scroller as the inbox does. The list is read
/// on connect and after every event, every page of it, only while the preference is on.
/// </summary>
internal sealed partial class ShellViewModel
{
    // A read stops after this many pages: the API pages by 60, and a cursor that never ends must not hold the follower.
    private const int MaxHomePages = 40;

    private bool _homeRowsWereShown;
    private bool _homeRowsWereChosen;

    /// <summary>Home's rows.</summary>
    public HomeRowsViewModel HomeRows { get; } = new();

    /// <summary>True when the preference shows Home as rows.</summary>
    public bool IsHomeRows { get; private set; }

    /// <summary>Home's rows show: Home with the rows preference, the page visible, and not the inbox over it.</summary>
    public bool IsHomeRowsShown => IsHome && IsHomeRows && !IsNeedsYouInbox && IsPageVisible;

    /// <summary>Shows Home as rows or as its panels (Settings' switch); rows are read at once when the API's address is known.</summary>
    /// <param name="rows">True for rows.</param>
    /// <returns>A task that completes when the rows are read; at once for the panels.</returns>
    internal async Task ShowHomeAsRows(bool rows)
    {
        if (IsHomeRows == rows)
        {
            return;
        }

        IsHomeRows = rows;
        Changed(nameof(IsHomeRows), nameof(IsHomeShown), nameof(IsHomeRowsShown), nameof(IsPagesShown));
        ShowNavCounts();
        if (rows && Health.ApiUrl() is { } url)
        {
            await ReadHomeRows(url, CancellationToken.None).ConfigureAwait(true);
        }
    }

    // why: a lane's reset time comes with no event, and its words change with the time (issue 5962); a page not shown is read when it is opened
    private bool IsHomeRowsBehind() => IsHomeRowsShown && HomeRows.IsResetBehind(_clock.GetLocalNow(), _clock.LocalTimeZone);

    private void ReadHomeRowsOnOpen()
    {
        var opened = IsHomeRowsShown && !_homeRowsWereShown;
        _homeRowsWereShown = IsHomeRowsShown;

        // why: Sindri stopping and coming back hides and shows the same page, which keeps the person's folds
        var chosen = IsHome && IsHomeRows && !IsNeedsYouInbox;
        if (chosen && !_homeRowsWereChosen)
        {
            HomeRows.Open();
        }

        _homeRowsWereChosen = chosen;

        if (opened && IsHomeRowsBehind() && Health.ApiUrl() is { } url)
        {
            _ = ReadHomeRows(url, CancellationToken.None);
        }
    }

    // Every page is read before any is shown, so the list never holds half of itself between two reads. A failed read leaves the rows as they
    // were; the next event reads again.
    private async Task ReadHomeRows(Uri url, CancellationToken cancellationToken)
    {
        if (!IsHomeRows)
        {
            return;
        }

        var pages = new List<HomeView>();
        string? after = null;
        do
        {
            var page = await _api.Home(url, after, cancellationToken).ConfigureAwait(true);
            if (page.IsError)
            {
                return;
            }

            pages.Add(page.Value);
            after = page.Value.Cursor;
        }
        while (after is not null && pages.Count < MaxHomePages);

        var minion = await ReadMinionPages(url, cancellationToken).ConfigureAwait(true);
        HomeRows.Show(pages, _clock.GetLocalNow(), _clock.LocalTimeZone, minion);
        ShowHomeCounts();
    }

    // The minion queue's pages, read after the owner's. A failed read leaves the queue out of this pass: the owner's rows must show whole, and the next event reads again.
    private async Task<IReadOnlyList<HomeView>> ReadMinionPages(Uri url, CancellationToken cancellationToken)
    {
        var pages = new List<HomeView>();
        string? after = null;
        do
        {
            var page = await _api.HomeMinion(url, after, cancellationToken).ConfigureAwait(true);
            if (page.IsError)
            {
                return [];
            }

            pages.Add(page.Value);
            after = page.Value.Cursor;
        }
        while (after is not null && pages.Count < MaxHomePages);

        return pages;
    }

    // [, ] and 1 to 5 switch Home's splits (spec §7.4).
    private bool HomeSplitKeyPressed(string key, bool inSheet) => !inSheet && IsHomeRowsShown && HomeRows.PressSplitKey(key);

    // While Home shows as rows its keys are the page's own: / focuses the filters and J or K enters the list. A, X, Y and Enter outside the list do
    // nothing, so a row selected on the hidden panels is never approved or opened unseen.
    private bool HomeRowsKeyPressed(string key, bool inSheet)
    {
        if (inSheet || !IsHomeRowsShown)
        {
            return false;
        }

        return key switch
        {
            "/" => HomeRows.FocusFilters(),
            "J" or "K" => FocusRows(),
            "A" or "X" or "Y" or "Enter" => true,
            _ => false,
        };

        bool FocusRows()
        {
            HomeRows.FocusRows();
            return true;
        }
    }
}
