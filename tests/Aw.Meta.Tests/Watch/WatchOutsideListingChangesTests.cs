using System.Globalization;
using Aw.Meta.Core.Commands;
using Aw.Meta.Features.Watch;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Reserve;

namespace Aw.Meta.Tests.Watch;

/// <summary>#4554: several ready pull requests outside the 50-PR listing are all counted, and their mergeable and state changes are reported like a listed one's.</summary>
public sealed class WatchOutsideListingChangesTests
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

    private static string View(int number, string state, string mergeable) =>
        string.Create(CultureInfo.InvariantCulture, $$"""{"number":{{number}},"state":"{{state}}","isDraft":false,"headRefOid":"abc{{number}}","mergeable":"{{mergeable}}","title":"t{{number}}","headRefName":"tools/gh-{{number}}","baseRefName":"main"}""");

    private static CommandResult Ok(string stdout) => new(0, stdout, string.Empty, TimedOut: false);

    [Fact, Trait("Lane", "unit")]
    public async Task Three_ready_prs_outside_the_listing_are_counted_and_their_changes_reported()
    {
        await _world.Ready();
        await _world.Receive("m1", "t1-api", "ready #250 079c2541");
        await _world.Receive("m2", "t1-ui", "ready #251 079c2542");
        await _world.Receive("m3", "t1-tools", "ready #252 079c2543");
        var polls251 = 0;
        var polls252 = 0;
        _ = _world.Runner
            .When("gh pr list", """[{"number":300,"state":"OPEN","isDraft":false,"headRefOid":"aaa1111","mergeable":"MERGEABLE","title":"t300","headRefName":"someone/else","baseRefName":"main"}]""")
            .When("git ls-remote origin main", "aaaaaaa1111111\trefs/heads/main\n")
            .When("git worktree list --porcelain", string.Empty)
            .When("gh pr view 250 --json state", _ => Ok(View(250, "OPEN", "MERGEABLE")))
            .When("gh pr view 251 --json state", _ => Ok(View(251, "OPEN", polls251++ == 0 ? "MERGEABLE" : "CONFLICTING")))
            .When("gh pr view 252 --json state", _ => Ok(View(252, polls252++ == 0 ? "OPEN" : "MERGED", "MERGEABLE")));

        var result = await Service().Handle(new WatchRequest(TimeSpan.FromSeconds(120), TimeSpan.FromSeconds(540), line => { _lines.Add(line); return ValueTask.CompletedTask; }), CancellationToken.None);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal("WATCH started: 3 open PR(s), main aaaaaaa", _lines[0]);
        Assert.Contains(_lines, line => string.Equals(line, "PR #251 mergeable CONFLICTING", StringComparison.Ordinal));
        Assert.Contains(_lines, line => string.Equals(line, "PR #252 merged", StringComparison.Ordinal));
        Assert.DoesNotContain(_lines, line => line.StartsWith("PR #250 ", StringComparison.Ordinal));
    }
}
