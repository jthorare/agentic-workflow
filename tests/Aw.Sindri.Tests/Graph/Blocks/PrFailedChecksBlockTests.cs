using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>Issue 6774, F7: 'pr_failed_checks' answers the failed checks of the newest head with the lines that explain each.</summary>
[Lane(TestLane.Unit)]
public sealed class PrFailedChecksBlockTests
{
    private static readonly PullRepo _repo = new("github.com", "acme", "app");

    private readonly FakePullRequests _pulls = new(["github.com"]);

    private FakePull Open() => _pulls.Add(_repo, 1, "feat/x", "sha1");

    private FakePull Red(string check, string log)
    {
        var pull = Open();
        pull.FailingChecks.Add(check);
        _pulls.CheckLogs[check] = log;
        return pull;
    }

    private async Task<JsonObject> Run()
    {
        var done = await new PrFailedChecksBlock(_pulls).Execute(BlockFakes.Context(new JsonObject { ["pull"] = "acme/app#1" }), TestContext.Current.CancellationToken);
        return Assert.IsType<JsonObject>(done.Value.Outputs["result"]);
    }

    private static JsonObject Only(JsonObject result) => Assert.IsType<JsonObject>(Assert.Single(result["failed"]!.AsArray()));

    [Fact]
    public async Task A_failed_check_answers_the_lines_around_its_failure_and_not_the_whole_log()
    {
        var noise = string.Join('\n', Enumerable.Range(1, 200).Select(static i => string.Create(CultureInfo.InvariantCulture, $"2026-01-01T00:00:00.0000000Z restoring package {i}")));
        _ = Red("unit", noise + "\n2026-01-01T00:00:01.0000000Z \u001b[31mnot ok 2 - prints json\u001b[0m\n  expected: 7\n  actual: \"7\"\n" + noise);

        var result = await Run();

        var failed = Only(result);
        var lines = failed["lines"]!.GetValue<string>();
        Assert.Equal(("https://github.com/acme/app/pull/1", "sha1", false, "failing"), (result["pull"]!.GetValue<string>(), result["head"]!.GetValue<string>(), result["moved"]!.GetValue<bool>(), result["checks"]!.GetValue<string>()));
        Assert.Equal("unit", failed["check"]!.GetValue<string>());
        Assert.Contains("\nnot ok 2 - prints json\n  expected: 7\n", lines, StringComparison.Ordinal);
        Assert.DoesNotContain("package 100\n", lines, StringComparison.Ordinal);
        Assert.True(failed["cut"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Checks_that_failed_come_before_checks_that_were_only_cancelled()
    {
        var pull = Open();
        var cancelled = Enumerable.Range(1, 10).Select(static i => string.Create(CultureInfo.InvariantCulture, $"job {i}")).ToList();
        pull.Checks = new PullChecks(PullChecksState.Failing, "sha1", [.. cancelled, "unit"], Passed: 0, Pending: 0,
            [.. cancelled.Select(static n => new PullCheckRun(n, "github-actions", "cancelled", "sha1", CompletedAt: null)),
             new PullCheckRun("unit", "github-actions", "cancelled", "sha1", CompletedAt: null), new PullCheckRun("unit", "github-actions", "failure", "sha1", CompletedAt: null)]);

        var first = Assert.IsType<JsonObject>((await Run())["failed"]!.AsArray()[0]);

        Assert.Equal(("unit", "failure"), (first["check"]!.GetValue<string>(), first["conclusion"]!.GetValue<string>()));
    }

    [Fact]
    public async Task A_log_without_a_failure_word_answers_its_last_lines()
    {
        _ = Red("build", string.Join('\n', Enumerable.Range(1, 100).Select(static i => string.Create(CultureInfo.InvariantCulture, $"step {i}"))));

        var lines = Only(await Run())["lines"]!.GetValue<string>();

        Assert.EndsWith("step 100", lines, StringComparison.Ordinal);
        Assert.DoesNotContain("step 50\n", lines, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_very_long_line_is_cut()
    {
        _ = Red("build", "error: " + new string('x', 5000));

        var failed = Only(await Run());

        Assert.True(failed["lines"]!.GetValue<string>().Length < 400);
        Assert.True(failed["cut"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData(PullChecksState.Passing, "passing")]
    [InlineData(PullChecksState.Pending, "pending")]
    [InlineData(PullChecksState.None, "none")]
    public async Task Nothing_failed_is_an_answer(PullChecksState state, string word)
    {
        Open().ChecksState = state;

        var result = await Run();

        Assert.Equal(word, result["checks"]!.GetValue<string>());
        Assert.Empty(result["failed"]!.AsArray());
    }

    [Fact]
    public async Task A_log_that_is_gone_is_a_note_and_not_an_error()
    {
        _ = Red("unit", "x");
        _pulls.CheckLogFailure = SindriErrors.ForgeNotFound.With("check 'unit' has no log");

        var failed = Only(await Run());

        Assert.Equal(string.Empty, failed["lines"]!.GetValue<string>());
        Assert.Equal("no log: it is gone, or the check wrote none", failed["note"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_head_that_moved_while_the_logs_were_read_is_said()
    {
        var pull = Red("unit", "error");
        _pulls.BeforeCheckLog = () => pull.HeadSha = "sha2";

        var result = await Run();

        Assert.Equal(("sha1", true), (result["head"]!.GetValue<string>(), result["moved"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task A_forge_that_cannot_be_reached_fails_the_step()
    {
        _ = Red("unit", "x");
        _pulls.CheckLogFailure = SindriErrors.ForgeUnavailable.With("no answer");

        var done = await new PrFailedChecksBlock(_pulls).Execute(BlockFakes.Context(new JsonObject { ["pull"] = "acme/app#1" }), TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.ForgeUnavailable.Code, done.Error.Code);
    }

    [Fact]
    public async Task Only_the_first_ten_failed_checks_are_read()
    {
        var pull = Open();
        foreach (var i in Enumerable.Range(1, 12))
        {
            pull.FailingChecks.Add(string.Create(CultureInfo.InvariantCulture, $"job {i}"));
        }

        var result = await Run();

        Assert.Equal(10, result["failed"]!.AsArray().Count);
        Assert.Equal(2, result["more"]!.GetValue<int>());
    }
}
