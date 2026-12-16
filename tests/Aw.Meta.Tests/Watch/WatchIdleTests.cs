using Aw.Meta.Core.Commands;
using Aw.Meta.Features.Watch;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Reserve;

namespace Aw.Meta.Tests.Watch;

// #4913: the watch reads the lanes' panes every poll, says LANE IDLE once a lane sits past its limit (20m by default) and LANE BUSY when it works again.
public sealed class WatchIdleTests
{
    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(120);
    private static readonly string _rule = new('─', 20);
    private readonly MetaWorld _world = new();
    private readonly List<string> _lines = [];

    private WatchService Service()
    {
        _ = _world.Runner
            .When("gh pr list", _ => new CommandResult(0, "[]", string.Empty, TimedOut: false))
            .When("git ls-remote origin main", _ => new CommandResult(0, "aaaaaaa1111111\trefs/heads/main\n", string.Empty, TimedOut: false));
        return new WatchService(
            _world.Config,
            new WatchPoller(_world.Repo, _world.Resources, _world.InboxCounts, _world.Values, Worlds.FollowUps(_world), Worlds.Reservation(_world), _world.Context),
            _world.Values,
            _world.Delay,
            _world.Clock,
            new LaneReport(_world.Monitor, _world.Values, idle: _world.Idle),
            _world.Board);
    }

    private async Task Watch(TimeSpan duration)
    {
        var result = await Service().Handle(new WatchRequest(_interval, duration, line => { _lines.Add(line); return ValueTask.CompletedTask; }), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
    }

    private IEnumerable<string> LaneLines() => _lines.Where(static l => l.StartsWith("LANE", StringComparison.Ordinal));

    // The fake pane reader: the api lane's screen at an empty prompt (idle) or with a turn running (busy).
    private void Screen(bool busy) =>
        _world.Panes.Show("t1-api", (busy ? "⏺ Reading files\n✻ Working… (esc to interrupt)\n" : "⏺ Done.\n") + _rule + "\n❯ \n" + _rule + "\n");

    [Fact, Trait("Lane", "unit")]
    public async Task A_lane_idle_past_its_limit_is_reported_once_across_re_armed_watches_then_busy_when_it_works()
    {
        await _world.Ready();
        _world.Panes.Put("t1-api", "claude");
        _world.Sessions.Add(A.Live("t1-api", "s-api"));
        _world.ClaudeTranscripts.Put("s-api", "{}\n", _world.Clock.GetUtcNow());
        Screen(busy: false);

        await Watch(TimeSpan.FromMinutes(30));
        await Watch(TimeSpan.FromMinutes(10));

        Assert.Equal(["LANE IDLE api 22m"], LaneLines(), StringComparer.Ordinal);

        Screen(busy: true);
        await Watch(TimeSpan.FromMinutes(6));

        Assert.Equal(["LANE IDLE api 22m", "LANE BUSY api"], LaneLines(), StringComparer.Ordinal);
    }
}
