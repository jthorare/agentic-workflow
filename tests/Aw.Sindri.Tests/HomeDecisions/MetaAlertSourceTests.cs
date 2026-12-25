using Aw.Kernel.Testing;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Features.HomeDecisions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.HomeDecisions;

/// <summary>The aw-meta bridge (issue 4918): health alerts from the event log become decision rows, in the queue that fits them, and a team name aw-meta cannot be trusted with is refused.</summary>
[Lane(TestLane.Unit)]
public sealed class MetaAlertSourceTests
{
    private static readonly DateTimeOffset _now = HomeRowSamples.Since;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static MetaEventRow Event(long id, string kind, string? lane, string fields) => new(id, _now.AddMinutes(id), kind, lane, fields);

    private static MetaBoardRead Board(MetaReadOutcome outcome, params MetaEventRow[] events) =>
        new("aw-dec17", outcome, [], [], events, Problem: null);

    private static MetaOwnerQueueSource Source(MetaBoardRead board) => new(new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused")) { Board = board }, new PassThroughScrubber());

    [Fact]
    public void A_lane_that_went_down_is_a_minion_alert_until_it_is_back_up()
    {
        var down = Event(1, "lane.down", "api", """{"lane":"api","reason":"no live session"}""");
        var up = Event(2, "lane.up", "api", """{"lane":"api","reason":"relaunched"}""");

        var open = MetaHealthAlerts.Open([down]);
        var closed = MetaHealthAlerts.Open([down, up]);

        var alert = Assert.Single(open);
        Assert.Equal(("lane-down:api", "Lane api is down: no live session", HomeChannel.Minion), (alert.Id, alert.Text, alert.Channel));
        Assert.Empty(closed);
    }

    [Fact]
    public void An_escalated_problem_is_the_owners_until_it_is_resolved()
    {
        var escalated = Event(5, "problem.escalated", lane: null, """{"session":"t1-api","key":"k1","kind":"retry-loop","tier":3}""");
        var resolved = Event(6, "problem.resolved", lane: null, """{"session":"t1-api","key":"k1","kind":"retry-loop","tier":3}""");

        var alert = Assert.Single(MetaHealthAlerts.Open([escalated]));

        Assert.Equal(("problem:t1-api:6ab9f1eb8f7d", "Session t1-api is stuck (retry-loop, tier 3)", HomeChannel.Owner), (alert.Id, alert.Text, alert.Channel));
        Assert.Empty(MetaHealthAlerts.Open([escalated, resolved]));
    }

    [Theory]
    [InlineData("lane.down", "a/b", """{"reason":"x"}""")]
    [InlineData("lane.down", "has space", """{"reason":"x"}""")]
    [InlineData("lane.down", null, "not json")]
    [InlineData("box.health", null, """{"mem_available_mb":10}""")]
    [InlineData("future.kind", "api", "{}")]
    public void A_name_that_could_climb_out_of_a_key_or_an_unknown_kind_raises_nothing(string kind, string? lane, string fields) =>
        Assert.Empty(MetaHealthAlerts.Open([Event(1, kind, lane, fields)]));

    [Fact]
    public void A_real_problem_key_with_bars_and_slashes_still_raises_the_alert()
    {
        var alert = Assert.Single(MetaHealthAlerts.Open([Event(5, "problem.escalated", lane: null, """{"session":"t1-api","key":"t1-api|nrg|retry-guard/1","tier":"4+"}""")]));

        Assert.DoesNotContain("|", alert.Id, StringComparison.Ordinal);
        Assert.DoesNotContain("/", alert.Id, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_open_alert_stays_when_100_newer_events_of_other_kinds_push_it_out_of_the_event_window()
    {
        var board = Board(MetaReadOutcome.Database, [.. Enumerable.Range(10, 100).Select(i => Event(i, "usage", lane: null, "{}"))]) with { AlertEvents = [Event(5, "lane.down", "api", "{}")] };

        var read = await Source(board).Read([], _now, Token);

        Expect.Sequence(["meta:aw-dec17/alert:lane-down:api"], read.Sightings.Select(static s => s.Key));
    }

    [Fact]
    public async Task The_source_raises_each_open_alert_as_a_decision_sighting_in_its_queue()
    {
        var source = Source(Board(MetaReadOutcome.Database, Event(1, "lane.down", "api", """{"reason":"gone"}"""), Event(2, "problem.escalated", lane: null, """{"session":"t1-web","key":"k","kind":"loop","tier":2}""")));

        var read = await source.Read([], _now, Token);

        Assert.True(read.Read.Ok);
        Expect.Sequence(["meta:aw-dec17/alert:lane-down:api", "meta:aw-dec17/alert:problem:t1-web:8254c329a928"], read.Sightings.Select(static s => s.Key));
        Assert.Equal([HomeChannel.Minion, HomeChannel.Owner], read.Sightings.Select(static s => s.Row.Channel));
        Assert.Equal("meta:aw-dec17/", read.Read.KeyPrefix);
    }

    [Fact]
    public async Task A_read_through_the_program_has_no_events_so_it_does_not_clear_the_alerts_it_never_looked_at()
    {
        var db = Source(Board(MetaReadOutcome.Database, Event(1, "lane.down", "api", """{"reason":"gone"}"""))).Read([], _now, Token);
        var held = HomePlanFold.Apply([], HomeDecisionReconcile.Plan((await db).Sightings, [], [], _now));

        var cli = await Source(Board(MetaReadOutcome.Cli)).Read(held, _now, Token);
        var plan = HomeDecisionReconcile.Plan(cli.Sightings, [cli.Read], held, _now);

        Assert.Empty(cli.Sightings);
        Assert.True(plan.IsEmpty);
        Assert.Empty(plan.Cleared);
    }

    [Fact]
    public async Task A_lane_that_came_back_up_clears_its_alert()
    {
        var down = Event(1, "lane.down", "api", """{"reason":"gone"}""");
        var first = await Source(Board(MetaReadOutcome.Database, down)).Read([], _now, Token);
        var held = HomePlanFold.Apply([], HomeDecisionReconcile.Plan(first.Sightings, [], [], _now));

        var next = await Source(Board(MetaReadOutcome.Database, down, Event(2, "lane.up", "api", "{}"))).Read(held, _now, Token);
        var plan = HomeDecisionReconcile.Plan(next.Sightings, [next.Read], held, _now);

        _ = Assert.Single(plan.Cleared);
    }

    [Theory]
    [InlineData("Bad Team")]
    [InlineData("../escape")]
    [InlineData("-lead")]
    public async Task A_team_name_the_reader_would_refuse_fails_the_read_and_raises_nothing(string team)
    {
        var board = new MetaBoardRead(team, MetaReadOutcome.Database, [new MetaOwnerQuestion(1, "lane", "Q?", _now, Answer: null, AnsweredAt: null)], [], [], Problem: null);

        var read = await new MetaOwnerQueueSource(new RawTeamReader(board), new PassThroughScrubber()).Read([], _now, Token);

        Assert.False(read.Read.Ok);
        Assert.Empty(read.Sightings);
    }

    // Answers a board read with a team name as given, the way a program that printed an odd name would.
    private sealed class RawTeamReader(MetaBoardRead board) : IMetaTeamReader
    {
        public ValueTask<MetaTeamRead> Read(CancellationToken cancellationToken) => ValueTask.FromResult(MetaTeamRead.NotAvailable("unused"));

        public ValueTask<MetaBoardRead> ReadBoard(string? team, CancellationToken cancellationToken) => ValueTask.FromResult(board);

        public ValueTask<MetaPrGate> ReadPrGate(string? team, int pr, CancellationToken cancellationToken) => ValueTask.FromResult(MetaPrGate.Empty(pr, team, MetaReadOutcome.Unavailable, "unused"));

        public ValueTask<MetaTeamsRead> ReadLiveTeams(CancellationToken cancellationToken) =>
            ValueTask.FromResult(new MetaTeamsRead(MetaReadOutcome.Cli, board.Team is null ? [] : [board.Team]));
    }
}
