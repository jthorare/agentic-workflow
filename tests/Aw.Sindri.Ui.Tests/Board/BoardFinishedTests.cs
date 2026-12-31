using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 5999: the fold "Finished (N)" under the Done column lists the finished cards and reopens one.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardFinishedTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private void Seed(int sent, int count)
    {
        var rows = Enumerable.Range(1, sent).Select(static i => new BoardCardRowView(
            string.Create(CultureInfo.InvariantCulture, $"crd_f{i}"), "Done", string.Create(CultureInfo.InvariantCulture, $"Old work {i}"), "ENG-1", Version: 3, UpdatedAt: BoardSamples.Noon)).ToList();
        _server.SeedBoards(BoardSamples.Typical with { Finished = rows, FinishedCount = count });
    }

    private async Task<BoardHubViewModel> Shown(int sent, int count)
    {
        Seed(sent, count);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon.AddDays(2)));
        await hub.Refresh(_url, Token);
        return hub;
    }

    [Fact]
    public async Task The_done_column_lists_them_closed_and_two_until_show_all()
    {
        var hub = await Shown(sent: 5, count: 5);
        var column = Assert.Single(hub.Columns, static c => c.HasFinished);
        var fold = column.Finished!;

        Assert.Equal(("Done", false, "5", 2, "Show all 5"), (column.Name, fold.IsOpen, fold.CountText, fold.Rows.Count, fold.MoreText));
        Assert.Equal("ENG-1 · 2d ago", fold.Rows[0].Line);

        await fold.MoreAsync(Token);

        Assert.Equal((5, false), (fold.Rows.Count, fold.HasMore));
    }

    [Fact]
    public async Task With_none_finished_no_column_has_the_fold()
    {
        var hub = await Shown(sent: 0, count: 0);

        Assert.DoesNotContain(hub.Columns, static c => c.HasFinished);
    }

    [Fact]
    public async Task With_many_each_click_names_and_reads_what_it_draws()
    {
        var hub = await Shown(sent: 120, count: 120);
        var fold = hub.Finished;
        Assert.Equal("Show 50 more", fold.MoreText);

        await fold.MoreAsync(Token);

        Assert.Equal((52, "Show 50 more"), (fold.Rows.Count, fold.MoreText));
        await fold.MoreAsync(Token);
        Assert.Equal((102, "Show all 120"), (fold.Rows.Count, fold.MoreText));
        Assert.Contains("get brd_1 finished 102", _server.BoardCallLog, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_closed_fold_asks_for_no_more_than_the_usual_rows()
    {
        var hub = await Shown(sent: 30, count: 30);
        await hub.Finished.ToggleAsync(Token);
        await hub.Finished.MoreAsync(Token);

        await hub.Finished.ToggleAsync(Token);
        await hub.Refresh(_url, Token);

        Assert.Equal("get brd_1", _server.BoardCallLog.Last(static c => c.StartsWith("get", StringComparison.Ordinal)));
        Assert.Equal((2, "Show all 30"), (hub.Finished.Rows.Count, hub.Finished.MoreText));
    }

    [Fact]
    public async Task The_filter_box_filters_the_open_fold_through_every_card()
    {
        var hub = await Shown(sent: 30, count: 30);
        await hub.Finished.ToggleAsync(Token);

        hub.FilterQuery = "work 17";
        await hub.Refresh(_url, Token);

        Assert.Equal("Old work 17", Assert.Single(hub.Finished.Rows).Title);
        Assert.False(hub.Finished.HasMore);
    }

    [Fact]
    public async Task A_redraw_keeps_the_rows_that_read_the_same()
    {
        var hub = await Shown(sent: 2, count: 2);
        var first = hub.Finished.Rows[0];

        Seed(sent: 3, count: 3);
        await hub.Refresh(_url, Token);

        Assert.Same(first, hub.Finished.Rows[0]);
        Assert.Equal("3", hub.Finished.CountText);
    }

    [Fact]
    public async Task A_second_click_while_a_reopen_runs_does_nothing()
    {
        var hub = await Shown(sent: 1, count: 1);
        var answered = new TaskCompletionSource();
        _server.HoldBoardCall("restore crd_f1", answered.Task);
        var row = hub.Finished.Rows[0];

        var first = hub.Finished.ReopenAsync(row, Token);
        await hub.Finished.ReopenAsync(row, Token);
        answered.SetResult();
        await first;

        _ = Assert.Single(_server.BoardCallLog, static c => string.Equals(c, "restore crd_f1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_refusal_shows_on_the_cards_row_and_the_next_success_clears_it()
    {
        var hub = await Shown(sent: 1, count: 1);
        var row = hub.Finished.Rows[0];
        _server.BoardWriteError = new Error("SND-CARD-409", ErrorKind.Conflict, "the card moved");

        await hub.Finished.ReopenAsync(row, Token);

        Assert.Contains("The card moved", row.FailedText, StringComparison.Ordinal);
        _server.BoardWriteError = null;
        await hub.Finished.ReopenAsync(row, Token);
        Assert.Equal((string.Empty, string.Empty), (row.FailedText, hub.Finished.FailedText));
    }
}
