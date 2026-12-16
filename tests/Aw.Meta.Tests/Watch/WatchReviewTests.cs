using Aw.Meta.Core.Commands;
using Aw.Meta.Features.Watch;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Reserve;

namespace Aw.Meta.Tests.Watch;

/// <summary>
/// #4904: a reviewer posted CHANGES_REQUESTED with inline threads on team pull requests and the watch printed nothing. The poll lists
/// state, draft, head and mergeable only, and the diff compares only those, so a new review or review comment is never a line.
/// </summary>
public sealed class WatchReviewTests
{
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

    private const string Clean = """{"reviewDecision":"","latestReviews":[],"reviews":[]}""";

    private const string ChangesRequested =
        """{"reviewDecision":"CHANGES_REQUESTED","latestReviews":[{"author":{"login":"reviewer"},"state":"CHANGES_REQUESTED","submittedAt":"2026-12-15T16:00:00Z","body":"see the threads"}],"reviews":[{"author":{"login":"reviewer"},"state":"CHANGES_REQUESTED","submittedAt":"2026-12-15T16:00:00Z","body":"see the threads"}]}""";

    private const string CommentedAgain =
        """{"reviewDecision":"CHANGES_REQUESTED","latestReviews":[{"author":{"login":"reviewer"},"state":"COMMENTED","submittedAt":"2026-12-15T16:10:00Z","body":"one more thing"}],"reviews":[{"author":{"login":"reviewer"},"state":"CHANGES_REQUESTED","submittedAt":"2026-12-15T16:00:00Z","body":"see the threads"},{"author":{"login":"reviewer"},"state":"COMMENTED","submittedAt":"2026-12-15T16:10:00Z","body":"one more thing"}]}""";

    // Pull request 190 as gh lists it, with the review fields merged in (the head never moves, so no head line hides a missing review line).
    private static string Row(string reviews) =>
        "[" + """{"number":190,"state":"OPEN","isDraft":false,"headRefOid":"aaa1111","mergeable":"MERGEABLE","title":"t190","headRefName":"tools/x","baseRefName":"main",""" + reviews[1..] + "]";

    // Three polls, one gh listing each; the watch then expires.
    private async Task Watch(params string[] polls)
    {
        await _world.Ready();
        var calls = 0;
        _ = _world.Runner
            .When("gh pr list", _ => new CommandResult(0, Row(polls[Math.Min(calls++, polls.Length - 1)]), string.Empty, TimedOut: false))
            .When("git ls-remote origin main", "aaaaaaa1111111\trefs/heads/main\n");

        var result = await Service().Handle(new WatchRequest(_interval, _interval * 4, line => { _lines.Add(line); return ValueTask.CompletedTask; }), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
    }

    private bool Said(string what) =>
        _lines.Exists(l => l.StartsWith("PR #190 ", StringComparison.Ordinal) && l.Contains(what, StringComparison.OrdinalIgnoreCase));

    [Fact, Trait("Lane", "unit")]
    public async Task A_new_changes_requested_review_is_a_watch_line()
    {
        await Watch(Clean, ChangesRequested, ChangesRequested);

        Assert.True(Said("changes requested") || Said("CHANGES_REQUESTED"), "no PR #190 line for the CHANGES_REQUESTED review; lines: " + string.Join(" | ", _lines));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_new_review_comment_is_a_watch_line()
    {
        await Watch(ChangesRequested, CommentedAgain, CommentedAgain);

        Assert.True(Said("review") || Said("comment"), "no PR #190 line for the new review comment; lines: " + string.Join(" | ", _lines));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_review_seen_in_the_first_poll_is_the_baseline_not_a_line()
    {
        await Watch(ChangesRequested, ChangesRequested, ChangesRequested);

        Assert.DoesNotContain(_lines, l => l.StartsWith("PR #190 ", StringComparison.Ordinal));
        Assert.Equal("WATCH started: 1 open PR(s), main aaaaaaa", _lines[0]);
    }
}
