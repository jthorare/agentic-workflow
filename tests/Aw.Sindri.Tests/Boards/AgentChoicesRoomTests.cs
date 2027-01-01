using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Usage;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.StartSession;
using Microsoft.Extensions.Time.Testing;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What the list of agents says about the usage each has left (issue 5696).</summary>
[Lane(TestLane.Unit)]
public sealed class AgentChoicesRoomTests
{
    private const string Claude = "claude-code";
    private const string Codex = "codex";

    private static readonly DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _seen = _now.AddMinutes(-10);
    private static readonly DateTimeOffset _soon = _now.AddHours(2);
    private static readonly DateTimeOffset _later = _now.AddDays(3);
    private static readonly LaunchId _first = LaunchId.From("LCH-" + new string('1', 32));
    private static readonly LaunchId _second = LaunchId.From("LCH-" + new string('2', 32));

    private readonly FakeLaunchFiles _files = new();

    private async Task<AgentChoice> Room(string agent, IUsageLimitReader? reader = null, AgentLaunches? launches = null)
    {
        var clock = new FakeTimeProvider(_now);
        var catalog = new AgentCatalog([AgentEntries.ClaudeCode, AgentEntries.Codex, AgentEntries.Antigravity]);
        var stops = new AgentLimitStops(_files, launches ?? new AgentLaunches(), clock);
        var service = new ListAgentChoicesService(catalog, new FakeStartChecks(), new FakeModelCatalog(), reader is null ? [] : [reader], stops, clock, UseKey.Picker(new InMemoryProfiles()));
        var listed = (await service.Handle(new ListAgentChoicesRequest(), TestContext.Current.CancellationToken)).Value.Agents;
        return Assert.Single(listed, a => string.Equals(a.Id.Value, agent, StringComparison.Ordinal));
    }

    private static FakeUsageLimitReader Reads(params UsageWindow[] windows) => new(Codex, windows) { ObservedAt = _seen };

    private static void Is(AgentChoice agent, AgentRoom room, double? left, DateTimeOffset? resets, DateTimeOffset readAt) =>
        Assert.Equal((room, left, resets, readAt), (agent.Room, agent.PercentLeft, agent.ResetsAt, agent.ReadAt));

    // A session of the agent stopped on its limit at the given time.
    private void Stopped(AgentLaunches launches, string agent, DateTimeOffset at)
    {
        launches.Add(_first, agent);
        _files.Open(_first);
        _files.HitLimit(_first, at);
    }

    [Fact]
    public async Task An_agent_with_no_reader_is_unknown() =>
        Is(await Room(Claude, Reads(new UsageWindow("5h", 41, _soon))), AgentRoom.Unknown, left: null, resets: null, _now);

    [Theory]
    [InlineData(UsageLimitState.Missing)]
    [InlineData(UsageLimitState.Unreadable)]
    public async Task A_reader_with_no_figure_is_unknown(UsageLimitState state) =>
        Is(await Room(Codex, new FakeUsageLimitReader(Codex) { State = state }), AgentRoom.Unknown, left: null, resets: null, _now);

    [Theory]
    [InlineData(89, "yes")]
    [InlineData(90, "low")]
    [InlineData(99.5, "low")]
    [InlineData(100, "out")]
    [InlineData(103, "out")]
    public async Task The_window_with_the_least_left_decides(double used, string room)
    {
        var agent = await Room(Codex, Reads(new UsageWindow("5h", 4, _soon), new UsageWindow("weekly", used, _later)));

        var expected = room switch
        {
            "yes" => AgentRoom.Yes,
            "low" => AgentRoom.Low,
            _ => AgentRoom.Out,
        };
        Is(agent, expected, Math.Max(0, 100 - used), _later, _seen);
    }

    [Fact]
    public async Task Two_used_up_windows_are_out_until_the_later_reset() =>
        Is(await Room(Codex, Reads(new UsageWindow("5h", 100, _soon), new UsageWindow("weekly", 100, _later))), AgentRoom.Out, left: 0, _later, _seen);

    [Fact]
    public async Task A_figure_past_its_reset_is_unknown() =>
        Is(await Room(Codex, Reads(new UsageWindow("5h", 100, _now), new UsageWindow("weekly", UsedPct: null, _seen))), AgentRoom.Unknown, left: null, resets: null, _now);

    [Fact]
    public async Task A_window_that_started_over_leaves_the_other_one_to_decide() =>
        Is(await Room(Codex, Reads(new UsageWindow("5h", 100, _now), new UsageWindow("weekly", 12.5, _later))), AgentRoom.Yes, left: 87.5, _later, _seen);

    [Fact]
    public async Task An_agent_whose_session_stopped_on_its_limit_is_out_with_no_invented_reset()
    {
        var launches = new AgentLaunches();
        Stopped(launches, Claude, _seen);

        Is(await Room(Claude, launches: launches), AgentRoom.Out, left: null, resets: null, _seen);
        Assert.Equal(AgentRoom.Unknown, (await Room("antigravity", launches: launches)).Room);
    }

    [Fact]
    public async Task A_stop_counts_for_five_hours()
    {
        var launches = new AgentLaunches();
        Stopped(launches, Claude, _now.AddHours(-5));

        Assert.Equal(AgentRoom.Unknown, (await Room(Claude, launches: launches)).Room);

        Stopped(launches, Claude, _now.AddHours(-5).AddSeconds(1));
        Assert.Equal(AgentRoom.Out, (await Room(Claude, launches: launches)).Room);
    }

    [Theory]
    [InlineData(Claude, 5, false, false)]
    [InlineData(Claude, -5, false, true)]
    [InlineData(Claude, 5, true, true)]   // why: a resumed session marks a turn end before it has asked the model anything
    [InlineData(Codex, 5, false, true)]
    public async Task Only_a_newer_turn_of_the_same_agent_shows_that_it_has_usage_again(string agent, int minutes, bool resumed, bool isOut)
    {
        var launches = new AgentLaunches();
        Stopped(launches, Claude, _seen);
        launches.Add(_second, agent, resumes: resumed ? _first : null);
        _files.Open(_second);
        _files.EndTurn(_second, _seen.AddMinutes(minutes));

        Assert.Equal(isOut ? AgentRoom.Out : AgentRoom.Unknown, (await Room(Claude, launches: launches)).Room);
    }

    [Theory]
    [InlineData(1, "out")]
    [InlineData(-1, "yes")]
    public async Task The_newer_of_a_figure_and_a_stop_decides(int minutes, string room)
    {
        var launches = new AgentLaunches();
        Stopped(launches, Codex, _seen.AddMinutes(minutes));

        var agent = await Room(Codex, Reads(new UsageWindow("5h", 41, _soon)), launches);

        Assert.Equal(string.Equals(room, "out", StringComparison.Ordinal) ? AgentRoom.Out : AgentRoom.Yes, agent.Room);
    }

    [Fact]
    public async Task A_used_up_figure_keeps_its_reset_after_a_newer_stop()
    {
        var launches = new AgentLaunches();
        Stopped(launches, Codex, _seen.AddMinutes(1));

        Is(await Room(Codex, Reads(new UsageWindow("5h", 100, _soon)), launches), AgentRoom.Out, left: 0, _soon, _seen);
    }

    [Fact]
    public async Task A_launches_view_that_can_not_be_read_leaves_the_agent_unknown()
    {
        var launches = new AgentLaunches { Broken = true };
        Stopped(launches, Claude, _seen);

        Assert.Equal(AgentRoom.Unknown, (await Room(Claude, launches: launches)).Room);
    }
}
