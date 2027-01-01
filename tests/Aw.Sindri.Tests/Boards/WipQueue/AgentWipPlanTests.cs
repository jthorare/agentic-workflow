using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards.WipQueue;

namespace Aw.Sindri.Tests.Boards.WipQueue;

/// <summary>Which waiting card gets a free agent slot.</summary>
[Lane(TestLane.Unit)]
public sealed class AgentWipPlanTests
{
    private static readonly BoardId _one = BoardId.From("brd-1");
    private static readonly BoardId _two = BoardId.From("brd-2");

    private static AgentWipWaiting Card(int number, BoardId? board = null, int? limit = null) =>
        new(BoardCardId.From(string.Create(CultureInfo.InvariantCulture, $"crd-{number}")), board ?? _one, "Build", limit, KnownInstants.Epoch.AddSeconds(number), KnownInstants.Epoch);

    private static string[] Stops(IReadOnlyList<AgentWipWaiting> queue, Dictionary<BoardId, int> taken, int? host, int open = 0, int? mostOpen = null) =>
        [.. queue.Select(w => AgentWipPlan.Of(queue, w.Card, new AgentWipTaken(taken, open), new AgentWipLimits(host, Board: null, mostOpen)).ToString())];

    [Fact]
    public void The_free_slots_go_to_the_cards_that_wait_longest()
    {
        var stops = Stops([Card(1), Card(2), Card(3), Card(4)], new() { [_one] = 1 }, host: 3);

        Assert.Equal(["None", "None", "Host", "Host"], stops);
    }

    [Fact]
    public void The_computers_limit_counts_the_agents_of_every_board()
    {
        var stops = Stops([Card(1), Card(2, _two)], new() { [_one] = 1, [_two] = 1 }, host: 3);

        Assert.Equal(["None", "Host"], stops);
    }

    [Fact]
    public void A_card_held_by_its_boards_limit_holds_back_no_card_of_another_board()
    {
        var stops = Stops([Card(1, _one, limit: 1), Card(2, _one, limit: 1), Card(3, _two)], new() { [_one] = 1 }, host: 2);

        Assert.Equal(["Board", "Board", "None"], stops);
    }

    [Fact]
    public void A_boards_limit_holds_without_one_for_the_computer()
    {
        var stops = Stops([Card(1, _one, limit: 1), Card(2, _one, limit: 1)], [], host: null);

        Assert.Equal(["None", "Board"], stops);
    }

    [Fact]
    public void A_boards_higher_limit_does_not_lift_the_computers()
    {
        var stops = Stops([Card(1, _one, limit: 9)], new() { [_two] = 2 }, host: 2);

        Assert.Equal(["Host"], stops);
    }

    [Fact]
    public void A_limit_lowered_below_what_runs_starts_nothing() =>
        Assert.Equal(["Host"], Stops([Card(1)], new() { [_one] = 5 }, host: 2));

    [Fact]
    public void Idle_sessions_count_for_the_open_limit_only() =>
        Assert.Equal(["None", "Open", "Open"], Stops([Card(1), Card(2), Card(3)], [], host: 3, open: 9, mostOpen: 10));
}
