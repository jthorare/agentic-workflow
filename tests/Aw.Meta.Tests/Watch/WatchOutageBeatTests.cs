using System.Globalization;
using Aw.Meta.Core;
using Aw.Meta.Core.Commands;
using Aw.Meta.Features.Watch;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Reserve;

namespace Aw.Meta.Tests.Watch;

/// <summary>
/// #4903: during a GitHub DNS outage `watch --until-event` stayed alive but stopped beating, so the stop gate asked to re-arm it 38 minutes later.
/// The heartbeat is written only after a whole poll, and a poll runs one gh call per pull request a lane sent as ready that the listing does not hold:
/// each call that hangs runs to its own limit and its failure is skipped, so one poll outlives the two intervals the stop gate allows a beat.
/// </summary>
public sealed class WatchOutageBeatTests
{
    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(120);
    private readonly MetaWorld _world = new();

    private WatchService Service() => new(
        _world.Config,
        new WatchPoller(_world.Repo, _world.Resources, _world.InboxCounts, _world.Values, FollowUps(), Worlds.Reservation(_world), _world.Context),
        _world.Values,
        _world.Delay,
        _world.Clock,
        new LaneReport(_world.Monitor, _world.Values),
        _world.Board);

    // With the team inputs, as DI builds it.
    private PollFollowUps FollowUps() => new(
        new WatchSweeper(_world.Config, _world.Sweeper, _world.Values),
        Worlds.QueueWatch(_world),
        new TeamPrInputs(_world.Repo, _world.Values, _world.Messages, _world.Paths, _world.WorktreeFiles));

    private static string View(int pr) =>
        string.Create(CultureInfo.InvariantCulture, $$"""{"number":{{pr}},"state":"OPEN","isDraft":false,"headRefOid":"abc{{pr}}","mergeable":"MERGEABLE","title":"t{{pr}}","headRefName":"tools/gh-{{pr}}","baseRefName":"main"}""");

    // How old the heartbeat is now; zero before the first beat (the stop gate then has nothing to call stale).
    private async Task<TimeSpan> BeatAge()
    {
        var beat = await _world.Values.Get(KvKeys.WatchHeartbeat, CancellationToken.None);
        return beat.IsSuccess && beat.Value is { } text && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
            ? _world.Clock.GetUtcNow() - at
            : TimeSpan.Zero;
    }

    // A lane sent each of these as ready; none is in the poll's listing, so every poll views each one with its own gh call.
    private async Task ReadyOutsideTheListing(params int[] prs)
    {
        foreach (var pr in prs)
        {
            await _world.Receive(string.Create(CultureInfo.InvariantCulture, $"m{pr}"), "t1-api", string.Create(CultureInfo.InvariantCulture, $"ready #{pr} 079c2541"));
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_heartbeat_stays_fresh_while_a_poll_waits_out_hung_gh_calls()
    {
        await _world.Ready();
        await ReadyOutsideTheListing(251, 252, 253, 254, 255);
        using var stop = new CancellationTokenSource();
        var lists = 0;
        var oldest = TimeSpan.Zero;
        _ = _world.Runner
            .When("gh pr list", _ =>
            {
                // The first poll is a good one; the outage starts with the second; the third poll is not needed.
                if (++lists == 3)
                {
                    stop.Cancel();
                }

                return new CommandResult(0, """[{"number":300,"state":"OPEN","isDraft":false,"headRefOid":"aaa1111","mergeable":"MERGEABLE","title":"t300","headRefName":"someone/else","baseRefName":"main"}]""", string.Empty, TimedOut: false);
            })
            .When("git ls-remote origin main", "aaaaaaa1111111\trefs/heads/main\n")
            .When("git worktree list --porcelain", string.Empty)
            .When("gh pr view", async request =>
            {
                if (lists < 2)
                {
                    var pr = int.Parse(request.Argv[3], CultureInfo.InvariantCulture);
                    return new CommandResult(0, View(pr), string.Empty, TimedOut: false);
                }

                // The outage: the call hangs until its limit kills it.
                var age = await BeatAge();
                oldest = age > oldest ? age : oldest;
                _world.Clock.Advance(request.Timeout);
                return new CommandResult(-1, string.Empty, string.Empty, TimedOut: true);
            });

        _ = await Record.ExceptionAsync(async () => await Service().Handle(new WatchRequest(_interval, TimeSpan.FromHours(1), _ => ValueTask.CompletedTask) { UntilEvent = true }, stop.Token));

        Assert.True(lists >= 2, "the outage poll never ran");
        Assert.True(oldest <= _interval * 2, $"the heartbeat was {oldest} old while the poll waited on gh: the stop gate calls a beat stale past {_interval * 2}");
    }
}
