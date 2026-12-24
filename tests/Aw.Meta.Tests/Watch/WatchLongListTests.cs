using System.Globalization;
using Aw.Meta.Core.Commands;
using Aw.Meta.Features.Watch;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Reserve;

namespace Aw.Meta.Tests.Watch;

/// <summary>
/// #5233: `gh pr list` with `comments` printed 353277 characters for 50 pull requests. The runner kept the last 64 KB, so the JSON lost
/// its start, did not parse, and every poll of `watch --until-event` ended with AW-META-012 "gh pr list printed something unexpected".
/// The scripted gh here answers as the real runner does: it keeps the last <see cref="CommandRequest.TailCharacters"/> characters of
/// what gh printed, so a call that asks for the default gets a cut answer.
/// </summary>
public sealed class WatchLongListTests
{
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

    private WatchRequest Request() =>
        new(TimeSpan.FromSeconds(120), TimeSpan.FromMinutes(10), line => { _lines.Add(line); return ValueTask.CompletedTask; }) { UntilEvent = true };

    // What the real runner gives back for a command that printed `stdout`: the last TailCharacters characters of it.
    private static CommandResult Printed(CommandRequest request, string stdout) =>
        new(0, stdout.Length > request.TailCharacters ? stdout[^request.TailCharacters..] : stdout, string.Empty, TimedOut: false);

    // One pull request as `gh pr list` prints it, with 40 conversation comments of 100 characters each by the team's own account
    // (our own comments are never a watch line): about 9 KB a row.
    private static string Row(int number)
    {
        var comment = $$"""{"author":{"login":"team-account"},"body":"{{new string('x', 100)}}","createdAt":"2026-12-16T09:00:00Z","viewerDidAuthor":true}""";
        return string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"number":{{number}},"state":"OPEN","isDraft":false,"headRefOid":"aaa{{number}}","mergeable":"MERGEABLE","title":"t{{number}}","headRefName":"tools/x{{number}}","baseRefName":"main","reviewDecision":"","latestReviews":[],"comments":[{{string.Join(',', Enumerable.Repeat(comment, 40))}}]}""");
    }

    private static string Listing(IEnumerable<int> numbers) => "[" + string.Join(',', numbers.Select(Row)) + "]";

    [Fact, Trait("Lane", "unit")]
    public async Task A_pull_request_list_over_64_KB_is_read_whole_and_the_watch_reports_the_event()
    {
        await _world.Ready();
        var before = Listing(Enumerable.Range(100, 20));
        var after = Listing(Enumerable.Range(100, 20).Prepend(190));
        Assert.True(before.Length > CommandRequest.DefaultTailCharacters, "the listing must be longer than the default tail");
        var calls = 0;
        _ = _world.Runner
            .When("gh pr list", request => Printed(request, ++calls == 1 ? before : after))
            .When("git ls-remote origin main", "aaaaaaa1111111\trefs/heads/main\n");

        var result = await Service().Handle(Request(), CancellationToken.None);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.DoesNotContain(_lines, l => l.StartsWith("WATCH ERROR", StringComparison.Ordinal));
        Assert.Contains(_lines, l => l.Contains("#190", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_branch_list_over_64_KB_is_read_whole()
    {
        // 200 pull requests (the call's --limit) whose head branch names are 400 characters long: about 100 KB.
        var json = "[" + string.Join(',', Enumerable.Range(1, 200).Select(n => string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"number":{{n}},"state":"OPEN","headRefName":"lane/{{new string('b', 400)}}-{{n}}","headRefOid":"abc{{n}}","mergedAt":null,"closedAt":null}"""))) + "]";
        Assert.True(json.Length > CommandRequest.DefaultTailCharacters, "the listing must be longer than the default tail");
        _ = _world.Runner.When("gh pr list", request => Printed(request, json));

        var result = await _world.Repo.Branches("/repo");

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal(Enumerable.Range(1, 200), result.Value.Select(p => p.Number));
    }
}
