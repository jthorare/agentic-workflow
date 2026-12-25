using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 6076: the board's top line names the card that waits first, says how many more wait, and keeps naming it under a filter.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardTopLineTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<BoardHubViewModel> Shown(ComposedBoardView board)
    {
        _server.SeedBoards(board);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        return hub;
    }

    [Fact]
    public async Task Of_three_waiting_cards_the_longest_waiting_is_named_and_two_more_are_counted()
    {
        var hub = await Shown(BoardTopLineSamples.Three);

        Assert.Equal(("crd_b", "2 more"), (hub.FirstWaiting?.Id, hub.MoreText));
    }

    [Fact]
    public async Task A_question_stands_before_an_older_card_that_only_waits()
    {
        var hub = await Shown(BoardTopLineSamples.Board(
            BoardTopLineSamples.Waiting("crd_a", "Export totals", 60),
            BoardTopLineSamples.Asking("crd_b", "Round fees", 5, "Which name should the setting get?")));

        Assert.Equal("crd_b", hub.FirstWaiting?.Id);
    }

    [Fact]
    public async Task With_no_waiting_card_nobody_is_named_and_the_facts_stay()
    {
        var hub = await Shown(BoardTopLineSamples.Board(BoardTopLineSamples.Quiet("crd_d", "Old notes")));

        Assert.Equal((null, string.Empty, "0 running · 1 open"), (hub.FirstWaiting, hub.MoreText, hub.FactsText));
    }

    [Fact]
    public async Task An_answer_from_another_place_names_the_next_card()
    {
        var hub = await Shown(BoardTopLineSamples.Three);

        _server.SeedBoards(BoardTopLineSamples.Board(BoardTopLineSamples.Waiting("crd_a", "Export totals", 30), BoardTopLineSamples.Quiet("crd_b", "Round fees")));
        await hub.Refresh(_url, Token);

        Assert.Equal(("crd_a", string.Empty), (hub.FirstWaiting?.Id, hub.MoreText));
    }

    [Fact]
    public async Task A_filter_that_hides_the_card_leaves_it_named()
    {
        var hub = await Shown(BoardTopLineSamples.Three);

        hub.FilterQuery = "no such card";

        Assert.Equal((0, "crd_b"), (hub.VisibleCards, hub.FirstWaiting?.Id));
    }

    [Fact]
    public async Task More_goes_to_the_next_waiting_card_and_round_again()
    {
        var hub = await Shown(BoardTopLineSamples.Three);
        var opened = new List<string?>();

        for (var press = 0; press < 3; press++)
        {
            hub.ShowNextWaiting();
            opened.Add(hub.SelectedCard?.Id);
        }

        Assert.Equal(["crd_a", "crd_c", "crd_b"], opened, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_press_opens_the_card_that_was_named_when_it_began()
    {
        var hub = await Shown(BoardTopLineSamples.Three);
        var named = hub.FirstWaiting;

        _server.SeedBoards(BoardTopLineSamples.Board(BoardTopLineSamples.Waiting("crd_a", "Export totals", 30), BoardTopLineSamples.Quiet("crd_b", "Round fees")));
        await hub.Refresh(_url, Token);
        hub.OpenWaiting(named);

        Assert.Equal("crd_b", hub.SelectedCard?.Id);
    }
}
