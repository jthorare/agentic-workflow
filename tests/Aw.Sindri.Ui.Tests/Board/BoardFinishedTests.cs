using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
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

    private async Task<BoardHubViewModel> Shown(int sent, int count)
    {
        var rows = Enumerable.Range(1, sent).Select(static i => new BoardCardRowView(
            string.Create(CultureInfo.InvariantCulture, $"crd_f{i}"), "Done", string.Create(CultureInfo.InvariantCulture, $"Old work {i}"), "ENG-1", Version: 3, UpdatedAt: BoardSamples.Noon)).ToList();
        _server.SeedBoards(BoardSamples.Typical with { Finished = rows, FinishedCount = count });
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
        Assert.Equal("ENG-1 · 2 days ago", fold.Rows[0].Line);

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
    public async Task Past_the_first_fifty_it_reads_fifty_more()
    {
        var hub = await Shown(sent: 50, count: 60);
        var fold = hub.Finished;
        await fold.MoreAsync(Token);

        Assert.Equal((true, "Show 50 more"), (fold.HasMore, fold.MoreText));
        await fold.MoreAsync(Token);

        Assert.Contains("get brd_1 finished 100", _server.BoardCallLog, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Reopen_calls_the_server_and_reads_the_board_again()
    {
        var hub = await Shown(sent: 1, count: 1);

        await hub.Finished.ReopenAsync(hub.Finished.Rows[0], Token);

        Assert.Contains("restore crd_f1", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.Equal(string.Empty, hub.Finished.FailedText);
    }
}
