using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Github;
using Aw.Meta.Core.Watch;
using Aw.Meta.Features.Watch;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Reserve;

namespace Aw.Meta.Tests.Watch;

/// <summary>
/// #4953: a reviewer who writes only on a pull request's main thread (a conversation comment, not a review) got no watch line. The poll
/// now reads `comments` and the newest one somebody else wrote is a line when it moves.
/// </summary>
public sealed class WatchCommentTests
{
    private const string Repo = "/repo";
    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(120);
    private readonly MetaWorld _world = new();
    private readonly List<string> _lines = [];

    private WatchService Service() => new(
        _world.Config,
        new WatchPoller(_world.Repo, _world.Resources, _world.InboxCounts, _world.Values, Worlds.FollowUps(_world), Worlds.Reservation(_world), _world.Context),
        _world.Values,
        _world.Delay,
        _world.Clock,
        new LaneReport(_world.Monitor, _world.Values),
        _world.Board);

    private const string Theirs = """{"author":{"login":"reviewer"},"body":"what about the empty case?","createdAt":"2026-12-16T09:00:00Z","viewerDidAuthor":false}""";
    private const string TheirsLater = """{"author":{"login":"reviewer"},"body":"and one more","createdAt":"2026-12-16T09:20:00Z","viewerDidAuthor":false}""";
    private const string Ours = """{"author":{"login":"team-account"},"body":"fixed in the next push","createdAt":"2026-12-16T09:10:00Z","viewerDidAuthor":true}""";

    // Pull request 190 as gh lists it, with these conversation comments (the head and the reviews never move, so only a comment can be a line).
    private static string Row(params string[] comments) =>
        """[{"number":190,"state":"OPEN","isDraft":false,"headRefOid":"aaa1111","mergeable":"MERGEABLE","title":"t190","headRefName":"tools/x","baseRefName":"main","reviewDecision":"","latestReviews":[],"comments":["""
        + string.Join(',', comments) + "]}]";

    // One gh listing per poll, the last one repeated; the watch then expires.
    private async Task Watch(params string[] polls)
    {
        await _world.Ready();
        var calls = 0;
        _ = _world.Runner
            .When("gh pr list", _ => new CommandResult(0, polls[Math.Min(calls++, polls.Length - 1)], string.Empty, TimedOut: false))
            .When("git ls-remote origin main", "aaaaaaa1111111\trefs/heads/main\n");

        var result = await Service().Handle(new WatchRequest(_interval, _interval * 4, line => { _lines.Add(line); return ValueTask.CompletedTask; }), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
    }

    private List<string> PrLines() => _lines.FindAll(static l => l.StartsWith("PR #190 ", StringComparison.Ordinal));

    private static List<string> Steps(WatchState state, params string[] polls)
    {
        var lines = new List<string>();
        foreach (var poll in polls)
        {
            var step = WatchDiff.Step(state, new WatchSnapshot(GhJson.List(poll)!, "m1", DiskLow: false));
            lines.AddRange(step.Lines);
            state = step.State;
        }

        return lines;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_new_conversation_comment_is_a_watch_line()
    {
        await Watch(Row(), Row(Theirs), Row(Theirs));

        Assert.Equal(["PR #190 new comment by reviewer"], PrLines(), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_poll_asks_gh_for_the_comments()
    {
        await Watch(Row());

        var list = _world.Runner.Requests.First(static r => string.Join(' ', r.Argv).Contains("gh pr list", StringComparison.Ordinal));
        Assert.Contains("comments", list.Argv[^1].Split(','), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_comment_seen_in_the_first_poll_is_the_baseline_not_a_line()
    {
        await Watch(Row(Theirs), Row(Theirs), Row(Theirs));

        Assert.Empty(PrLines());
        Assert.Equal("WATCH started: 1 open PR(s), main aaaaaaa", _lines[0]);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_comment_by_the_teams_own_account_is_not_a_line()
    {
        await Watch(Row(Theirs), Row(Theirs, Ours), Row(Theirs, Ours));

        Assert.Empty(PrLines());
    }

    [Fact, Trait("Lane", "unit")]
    public void A_comment_by_somebody_else_is_a_line_when_the_team_replied_in_the_same_poll() =>
        Assert.Equal(["PR #190 new comment by reviewer"], Steps(WatchState.Initial, Row(), Row(Theirs, Ours), Row(Theirs, Ours)), StringComparer.Ordinal);

    [Fact, Trait("Lane", "unit")]
    public void Each_newer_comment_is_one_line() =>
        Assert.Equal(
            ["PR #190 new comment by reviewer", "PR #190 new comment by reviewer"],
            Steps(WatchState.Initial, Row(), Row(Theirs), Row(Theirs, Ours), Row(Theirs, Ours, TheirsLater), Row(Theirs, Ours, TheirsLater)),
            StringComparer.Ordinal);

    [Theory, Trait("Lane", "unit")]
    [InlineData("pr|190|1|0|aaa1111|MERGEABLE")]
    [InlineData("pr|190|1|0|aaa1111|MERGEABLE|-|-|-|-")]
    public void Memory_kept_before_the_comments_were_read_makes_the_first_read_the_baseline(string kept)
    {
        var state = WatchMemory.Parse("repo=" + Repo + "\nmain=m1\n" + kept + "\n", Repo, WatchResources.None);
        Assert.True(state.Initialized);

        Assert.Empty(Steps(state, Row(Theirs), Row(Theirs)));
        Assert.Equal(["PR #190 new comment by reviewer"], Steps(state, Row(Theirs), Row(Theirs, TheirsLater)), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_comments_survive_the_kept_form_so_a_comment_in_the_gap_between_runs_is_a_line()
    {
        var before = WatchDiff.Step(WatchState.Initial, new WatchSnapshot(GhJson.List(Row(Theirs))!, "m1", DiskLow: false)).State;

        var state = WatchMemory.Parse(WatchMemory.Format(Repo, before), Repo, WatchResources.None);

        Assert.Equal(new PrComments(1, "reviewer", DateTimeOffset.Parse("2026-12-16T09:00:00Z", System.Globalization.CultureInfo.InvariantCulture)), state.Prs[190].Comments);
        Assert.Equal(["PR #190 new comment by reviewer"], Steps(state, Row(Theirs, TheirsLater)), StringComparer.Ordinal);
    }
}
