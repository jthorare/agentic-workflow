using Aw.Meta.Core;
using Aw.Meta.Core.Merge;
using Aw.Meta.Features.Watch;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Reserve;

namespace Aw.Meta.Tests.Watch;

/// <summary>#4554: a pull request that is only in the merge queue (no ready message), open and outside the 50-PR listing, is still counted by the watch.</summary>
public sealed class WatchQueuedOnlyOpenPrOutOfListTests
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

    private PollFollowUps FollowUps() => new(
        new WatchSweeper(_world.Config, _world.Sweeper, _world.Values),
        Worlds.QueueWatch(_world),
        new TeamPrInputs(_world.Repo, _world.Values, _world.Messages, _world.Paths, _world.WorktreeFiles));

    [Fact, Trait("Lane", "unit")]
    public async Task An_open_queued_pr_with_no_ready_message_out_of_the_listing_is_counted()
    {
        await _world.Ready();
        _ = await _world.Values.Set(KvKeys.MergeQueued, MergeQueued.With(stored: null, new QueuedMerge(250, _world.Clock.GetUtcNow(), "079c2541")), CancellationToken.None);
        _ = _world.Runner
            .When("gh pr list", """[{"number":300,"state":"OPEN","isDraft":false,"headRefOid":"aaa1111","mergeable":"MERGEABLE","title":"t300","headRefName":"someone/else","baseRefName":"main"}]""")
            .When("git ls-remote origin main", "aaaaaaa1111111\trefs/heads/main\n")
            .When("git worktree list --porcelain", string.Empty)
            .When("gh pr view 250 --json state", """{"number":250,"state":"OPEN","isDraft":false,"headRefOid":"abc1234","mergeable":"MERGEABLE","title":"t250","headRefName":"tools/gh-250","baseRefName":"main"}""");

        var result = await Service().Handle(new WatchRequest(TimeSpan.FromSeconds(120), TimeSpan.FromSeconds(120), line => { _lines.Add(line); return ValueTask.CompletedTask; }), CancellationToken.None);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal("WATCH started: 1 open PR(s), main aaaaaaa", _lines[0]);
    }
}
