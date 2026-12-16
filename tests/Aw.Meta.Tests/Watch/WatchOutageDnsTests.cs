using System.Globalization;
using Aw.Meta.Core;
using Aw.Meta.Core.Commands;
using Aw.Meta.Features.Watch;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Reserve;

namespace Aw.Meta.Tests.Watch;

/// <summary>
/// #4903, the trigger as reported: gh fails at once with "Could not resolve host: github.com" (no hang). A poll stops its gh calls at the
/// first such failure, and the heartbeat stays fresh both while the per-PR views fail and while the listing itself fails.
/// </summary>
public sealed class WatchOutageDnsTests
{
    private const string Dns = "fatal: unable to access 'https://github.com/x/y/': Could not resolve host: github.com";
    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(120);
    private readonly MetaWorld _world = new();
    private readonly List<string> _lines = [];
    private int _lists;
    private int _outageViews;
    private TimeSpan _oldest;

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

    private WatchRequest Request() => new(_interval, TimeSpan.FromHours(1), line => { _lines.Add(line); return ValueTask.CompletedTask; }) { UntilEvent = true };

    private static CommandResult DnsFailure() => new(1, string.Empty, Dns, TimedOut: false);

    private static string Listing() =>
        """[{"number":300,"state":"OPEN","isDraft":false,"headRefOid":"aaa1111","mergeable":"MERGEABLE","title":"t300","headRefName":"someone/else","baseRefName":"main"}]""";

    private static string View(int pr) =>
        string.Create(CultureInfo.InvariantCulture, $$"""{"number":{{pr}},"state":"OPEN","isDraft":false,"headRefOid":"abc{{pr}}","mergeable":"MERGEABLE","title":"t{{pr}}","headRefName":"tools/gh-{{pr}}","baseRefName":"main"}""");

    // How old the heartbeat is now; zero before the first beat.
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

    // Three polls: the first a good one, the second in the outage (every view fails at once on DNS), the third stopped by `stop`.
    private void ScriptViewOutage(CancellationTokenSource stop)
    {
        _ = _world.Runner
            .When("gh pr list", _ =>
            {
                if (++_lists == 3)
                {
                    stop.Cancel();
                }

                return new CommandResult(0, Listing(), string.Empty, TimedOut: false);
            })
            .When("git ls-remote origin main", "aaaaaaa1111111\trefs/heads/main\n")
            .When("git worktree list --porcelain", string.Empty)
            .When("gh pr view", async request =>
            {
                if (_lists < 2)
                {
                    return new CommandResult(0, View(int.Parse(request.Argv[3], CultureInfo.InvariantCulture)), string.Empty, TimedOut: false);
                }

                // Only the outage poll counts: the stopped third poll may still view before the stop lands.
                if (_lists == 2)
                {
                    _outageViews++;
                    var age = await BeatAge();
                    _oldest = age > _oldest ? age : _oldest;
                }

                return DnsFailure();
            });
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_dns_failure_of_one_view_skips_the_polls_other_views()
    {
        await _world.Ready();
        await ReadyOutsideTheListing(251, 252, 253, 254, 255);
        using var stop = new CancellationTokenSource();
        ScriptViewOutage(stop);

        _ = await Record.ExceptionAsync(async () => await Service().Handle(Request(), stop.Token));

        Assert.True(_lists >= 3, "the outage poll never ended");
        Assert.Equal(1, _outageViews);
        Assert.True(_oldest <= _interval * 2, $"the heartbeat was {_oldest} old during the outage poll");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_watch_in_a_failing_streak_keeps_beating_while_the_listing_fails()
    {
        await _world.Ready();
        // The earlier run ended on a failing poll, so this run's failures print nothing and the watch keeps polling.
        _ = await _world.Values.Set(KvKeys.WatchFailing, "1", CancellationToken.None);
        using var stop = new CancellationTokenSource();
        var (lists, oldest) = (0, TimeSpan.Zero);
        _ = _world.Runner.When("gh pr list", async _ =>
        {
            // Three polls, each tried 1 + TransientGhError.Retries times.
            if (++lists >= 12)
            {
                await stop.CancelAsync();
            }

            var age = await BeatAge();
            oldest = age > oldest ? age : oldest;
            return DnsFailure();
        });

        _ = await Record.ExceptionAsync(async () => await Service().Handle(Request(), stop.Token));

        Assert.True(lists >= 12, "the watch stopped polling while gh pr list failed");
        Assert.DoesNotContain(_lines, l => l.StartsWith("WATCH ERROR", StringComparison.Ordinal));
        Assert.True(oldest <= _interval * 2, $"the heartbeat was {oldest} old while gh pr list failed");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_first_failed_poll_of_a_streak_still_beats_before_the_watch_ends_on_its_error()
    {
        await _world.Ready();
        _ = _world.Runner.When("gh pr list", _ => DnsFailure());

        var result = await Service().Handle(Request(), CancellationToken.None);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.StartsWith("WATCH ERROR: AW-META-012", _lines[0], StringComparison.Ordinal);
        Assert.Equal(_world.Clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture), (await _world.Values.Get(KvKeys.WatchHeartbeat, CancellationToken.None)).Value);
    }
}
