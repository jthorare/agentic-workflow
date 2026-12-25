using Aw.Kernel;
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

    private long _homeReadGeneration;

    /// <summary>Home's rows.</summary>
    public HomeRowsViewModel HomeRows { get; } = new();

    /// <summary>True when the preference shows Home as rows.</summary>
    public bool IsHomeRows { get; private set; }

    /// <summary>Home's rows show: Home with the rows preference, the page visible, and not the inbox over it.</summary>
    public bool IsHomeRowsShown => IsHome && IsHomeRows && !IsNeedsYouInbox && IsPageVisible;

    private void InitHomeRows()
    {
        HomeRows.RetryRequested += (_, _) => _ = RetryHomeRows();
        Health.Follow(ReadHomeRows);
    }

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
        if (!rows)
        {
            _homeReadGeneration++;
        }

        Changed(nameof(IsHomeRows), nameof(IsHomeShown), nameof(IsHomeRowsShown), nameof(IsPagesShown));
        ShowNavCounts();
        if (rows && Health.ApiUrl() is { } url)
        {
            await ReadHomeRows(url, CancellationToken.None).ConfigureAwait(true);
        }
    }

    /// <summary>Reads Home's rows again for the Try again button; does nothing while rows are off or the API's address is unknown.</summary>
    /// <returns>A task that completes when the read ends.</returns>
    internal async Task RetryHomeRows()
    {
        if (IsHomeRows && Health.ApiUrl() is { } url)
        {
            HomeRows.IsRetrying = true;
            try
            {
                await ReadHomeRows(url, CancellationToken.None).ConfigureAwait(true);
            }
            finally
            {
                HomeRows.IsRetrying = false;
            }
        }
    }

    // Every page is read before any is shown, so the list never holds half of itself between two reads. A newer read (or switching back to panels)
    // supersedes an earlier one, which drops its answer. A failed first read shows a failed line with Try again; a failed refresh keeps the old rows with a line above them.
    private async Task ReadHomeRows(Uri url, CancellationToken cancellationToken)
    {
        if (!IsHomeRows)
        {
            return;
        }

        var generation = ++_homeReadGeneration;
        var owner = await ReadPages(after => _api.Home(url, after, cancellationToken), generation).ConfigureAwait(true);
        if (IsSuperseded(generation))
        {
            return;
        }

        if (owner.Error is not null)
        {
            HomeRows.ReadFailed(owner.Error.Message);
            return;
        }

        var minion = await ReadPages(after => _api.HomeMinion(url, after, cancellationToken), generation).ConfigureAwait(true);
        if (IsSuperseded(generation))
        {
            return;
        }

        // A failed minion read never holds the owner's rows back: they show, the minion rows of the last read stay, and the refresh line says why.
        var minionRead = new HomeMinionRead(minion.Pages, minion.Truncated, Failed: minion.Error is not null);
        HomeRows.Show(owner.Pages, _clock.GetLocalNow(), _clock.LocalTimeZone, minionRead, owner.Truncated);
        if (minion.Error is not null)
        {
            HomeRows.ReadFailed(minion.Error.Message);
        }

        ShowHomeCounts();
    }

    private bool IsSuperseded(long generation) => !IsHomeRows || generation != _homeReadGeneration;

    // One queue's pages, followed to the cap. A superseded or failed read hands back no pages.
    private async Task<PageBatch> ReadPages(Func<string?, Task<Result<HomeView>>> read, long generation)
    {
        var pages = new List<HomeView>();
        string? after = null;
        do
        {
            var page = await read(after).ConfigureAwait(true);
            if (IsSuperseded(generation))
            {
                return new PageBatch([], Truncated: false);
            }

            if (page.IsError)
            {
                return new PageBatch([], Truncated: false, page.Error);
            }

            pages.Add(page.Value);
            after = page.Value.Cursor;
        }
        while (after is not null && pages.Count < MaxHomePages);

        return new PageBatch(pages, after is not null);
    }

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

    private sealed record PageBatch(IReadOnlyList<HomeView> Pages, bool Truncated, Error? Error = null);
}
