using Aw.Meta.Core.Commands;
using Aw.Meta.Features.Watch;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Reserve;

namespace Aw.Meta.Tests.Watch;

/// <summary>#4554: the poll lists only the 50 newest pull requests, so in a busy repo a lane's ready pull request that is still open fell out of the watch: the start line said 0 open and its head changes were never reported.</summary>
public sealed class WatchOpenPrOutOfListTests
{
    private readonly MetaWorld _world = new();
    private readonly List<string> _lines = [];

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

    private static string View(string head) =>
        $$"""{"number":250,"state":"OPEN","isDraft":false,"headRefOid":"{{head}}","mergeable":"MERGEABLE","title":"t250","headRefName":"tools/gh-250","baseRefName":"main"}""";

    [Fact, Trait("Lane", "unit")]
    public async Task An_open_ready_pr_out_of_the_listing_is_watched()
    {
        await _world.Ready();
        await _world.Receive("m1", "t1-api", "ready #250 079c2541");
        var views = 0;
        _ = _world.Runner
            .When("gh pr list", """[{"number":300,"state":"OPEN","isDraft":false,"headRefOid":"aaa1111","mergeable":"MERGEABLE","title":"t300","headRefName":"someone/else","baseRefName":"main"}]""")
            .When("git ls-remote origin main", "aaaaaaa1111111\trefs/heads/main\n")
            .When("git worktree list --porcelain", string.Empty)
            .When("gh pr view 250 --json state", _ => new CommandResult(0, View(views++ == 0 ? "abc1234" : "def5678"), string.Empty, TimedOut: false));

        var result = await Service().Handle(new WatchRequest(TimeSpan.FromSeconds(120), TimeSpan.FromSeconds(240), line => { _lines.Add(line); return ValueTask.CompletedTask; }), CancellationToken.None);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal("WATCH started: 1 open PR(s), main aaaaaaa", _lines[0]);
        Assert.Contains(_lines, line => string.Equals(line, "PR #250 head def5678", StringComparison.Ordinal));
    }
}
