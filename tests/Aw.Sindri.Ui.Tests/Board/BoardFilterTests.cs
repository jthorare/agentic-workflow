using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The live search filter stays on its board, shows how many cards it hides, and says when nothing matches.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardFilterTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private BoardHubViewModel NewHub() =>
        new(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());

    [Fact]
    public async Task A_board_switch_clears_the_filter()
    {
        var first = BoardSamples.Typical;
        var second = first with { Board = first.Board with { Id = "brd_other", Name = "Other" } };
        _server.SeedBoards(first, second);
        var hub = NewHub();
        await hub.Refresh(_url, Token);

        hub.FilterQuery = "zzz";
        Assert.Equal(0, hub.VisibleCards);

        await hub.Pick("brd_other", Token);

        Assert.Equal(string.Empty, hub.FilterQuery);
        Assert.True(hub.VisibleCards > 0);
        Assert.Equal((first.Cards ?? []).Count + (first.PrOnly ?? []).Count, hub.VisibleCards);
    }

    [Fact]
    public async Task The_same_board_read_again_keeps_the_filter()
    {
        var first = BoardSamples.Typical;
        _server.SeedBoards(first);
        var hub = NewHub();
        await hub.Refresh(_url, Token);

        hub.FilterQuery = "zzz";
        var cards = first.Cards ?? [];
        var updated = first with
        {
            Cards =
            [
                cards[0] with { Card = cards[0].Card with { Title = "Rate limit the export v2" } },
                .. cards.Skip(1),
            ],
        };
        _server.SeedBoards(updated);
        await hub.Refresh(_url, Token);

        Assert.Equal("zzz", hub.FilterQuery);
    }

    [Fact]
    public async Task A_filtered_column_says_shown_of_total_and_no_match()
    {
        var board = BoardSamples.Board(
            [
                BoardSamples.Card("crd_1", "In Progress", "Alpha export"),
                BoardSamples.Card("crd_2", "In Progress", "Beta import"),
            ],
            [],
            leftBehind: 0,
            BoardSamples.Github);
        _server.SeedBoards(board);
        var hub = NewHub();
        await hub.Refresh(_url, Token);

        var progress = hub.Columns.Single(static c => string.Equals(c.Key, "In Progress", StringComparison.Ordinal));
        var empty = hub.Columns.Single(static c => string.Equals(c.Key, "Backlog", StringComparison.Ordinal));

        hub.FilterQuery = "Alpha";
        Assert.Equal(("1 of 2", "In Progress, 1 of 2 cards", "No cards"), (progress.CountText, progress.AccessibleName, progress.EmptyText));
        Assert.Equal(("0", "Backlog, 0 cards", "No cards"), (empty.CountText, empty.AccessibleName, empty.EmptyText));

        hub.FilterQuery = "zzz";
        Assert.Equal(("0 of 2", "In Progress, 0 of 2 cards", "No cards match"), (progress.CountText, progress.AccessibleName, progress.EmptyText));
        Assert.Equal(("0", "Backlog, 0 cards", "No cards"), (empty.CountText, empty.AccessibleName, empty.EmptyText));

        hub.ClearFilter();
        Assert.Equal(("2", "In Progress, 2 cards", "No cards"), (progress.CountText, progress.AccessibleName, progress.EmptyText));
    }
}
