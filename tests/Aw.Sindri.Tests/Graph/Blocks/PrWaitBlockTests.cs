using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Features.WaitForPullRequest;
using Aw.Sindri.Testing.Forge;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>#5511 PR 1: 'pr_wait' decides from one read of the pull request; the MCP twin blocks and gives up.</summary>
[Lane(TestLane.Unit)]
public sealed class PrWaitBlockTests
{
    private static readonly PullRepo _repo = new("github.com", "acme", "app");

    private readonly FakePullRequests _pulls = new(["github.com"]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private FakePull Open() => _pulls.Add(_repo, 1, "feat/x", "sha1");

    private async Task<JsonObject> Run(string until = "checks_done")
    {
        var done = await new PrWaitBlock(_pulls).Execute(BlockFakes.Context(new JsonObject { ["pr"] = "acme/app#1", ["until"] = until }), Token);
        return new JsonObject(done.Value.Outputs.Select(static o => KeyValuePair.Create(o.Key, o.Value?.DeepClone())));
    }

    [Fact]
    public async Task Pending_checks_are_not_met()
    {
        Open().ChecksState = PullChecksState.Pending;

        var outputs = await Run();

        Assert.False(outputs["met"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Green_checks_on_the_head_are_met()
    {
        Open().ChecksState = PullChecksState.Passing;

        var outputs = await Run("checks_pass");

        Assert.True(outputs["met"]!.GetValue<bool>());
        Assert.Equal("checks_passed", outputs["reason"]!.GetValue<string>());
    }

    [Fact]
    public async Task Green_checks_of_an_older_head_are_not_met()
    {
        var pull = Open();
        pull.ChecksState = PullChecksState.Passing;
        pull.ChecksSha = "older";

        Assert.False((await Run("checks_pass"))["met"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Waiting_for_green_ends_at_once_when_the_checks_finished_red()
    {
        var pull = Open();
        pull.ChecksState = PullChecksState.Failing;
        pull.FailingChecks.Add("build");

        var outputs = await Run("checks_pass");

        Assert.True(outputs["met"]!.GetValue<bool>());
        Assert.Equal("checks_failed", outputs["reason"]!.GetValue<string>());
    }

    [Fact]
    public void A_long_timeout_stretches_the_interval() =>
        Assert.Equal(TimeSpan.FromSeconds(288), PrWaitBlock.IntervalOf(new JsonObject { ["timeoutSeconds"] = 43200 }));

    [Fact]
    public async Task A_merged_pull_request_ends_every_wait()
    {
        Open().State = PullState.Merged;

        var outputs = await Run("checks_pass");

        Assert.True(outputs["met"]!.GetValue<bool>());
        Assert.Equal("merged", outputs["state"]!.GetValue<string>());
    }

    [Fact]
    public async Task Attention_fires_on_failed_checks()
    {
        var pull = Open();
        pull.ChecksState = PullChecksState.Failing;
        pull.FailingChecks.Add("build");

        var outputs = await Run("attention");

        Assert.Equal("checks_failed", outputs["reason"]!.GetValue<string>());
        Assert.Equal("build", outputs["failing"]![0]!.GetValue<string>());
    }

    [Fact]
    public async Task Attention_counts_only_the_threads_that_are_still_open()
    {
        var pull = Open();
        _ = _pulls.SeedThread(pull.Link, "Fixed already");
        _ = _pulls.SeedThread(pull.Link, "Please fix this");
        pull.Threads[0] = pull.Threads[0] with { Resolved = true };

        var outputs = await Run("attention");

        Assert.Equal("open_threads", outputs["reason"]!.GetValue<string>());
        Assert.Equal(1, outputs["unresolvedThreads"]!.GetValue<int>());
    }

    [Fact]
    public void The_config_is_checked()
    {
        var block = new PrWaitBlock(_pulls);

        Assert.Empty(block.CheckConfig(new JsonObject { ["pr"] = "acme/app#1", ["until"] = "merged", ["timeoutSeconds"] = 600 }));
        Assert.Equal("pr,until,timeoutSeconds,intervalSeconds", string.Join(',', block.CheckConfig(new JsonObject { ["until"] = "soon", ["timeoutSeconds"] = 0, ["intervalSeconds"] = 5 }).Select(static p => p.Field)));
    }

    [Fact]
    public void An_owner_name_number_becomes_a_pull_link() =>
        Assert.Equal("https://github.com/acme/app/pull/42", PrWaitBlock.LinkOf("Acme/App#42"));

    [Fact]
    public async Task The_tool_answers_at_once_when_the_wait_is_over()
    {
        Open().ChecksState = PullChecksState.Passing;

        var answer = await new WaitForPullRequestService(_pulls, new FakeTimeProvider()).Handle(new WaitForPullRequestRequest("acme/app#1"), Token);

        Assert.True(answer.Value.Met);
        Assert.False(answer.Value.TimedOut);
    }

    [Fact]
    public async Task The_tool_gives_up_when_its_timeout_cannot_fit_another_read()
    {
        Open().ChecksState = PullChecksState.Pending;

        var answer = await new WaitForPullRequestService(_pulls, new FakeTimeProvider()).Handle(new WaitForPullRequestRequest("acme/app#1", TimeoutSeconds: 4, IntervalSeconds: 5), Token);

        Assert.True(answer.Value.TimedOut);
        Assert.False(answer.Value.Met);
    }

    [Fact]
    public async Task The_tool_refuses_an_unknown_until()
    {
        _ = Open();

        var answer = await new WaitForPullRequestService(_pulls, new FakeTimeProvider()).Handle(new WaitForPullRequestRequest("acme/app#1", "soon"), Token);

        Assert.True(answer.IsError);
    }

    [Theory]
    [InlineData("checks_done", "checks_cancelled", "cancelled")]
    [InlineData("checks_pass", "checks_cancelled", "cancelled")]
    [InlineData("attention", "checks_cancelled", "cancelled")]
    [InlineData("checks_done", "checks_failed", "cancelled", "failure")]
    [InlineData("checks_done", "checks_failed", "timed_out")]
    public void A_cancelled_check_is_not_reported_as_a_failed_one(string until, string reason, params string[] conclusions)
    {
        var runs = conclusions.Select(static (c, i) => new PullCheckRun(string.Create(CultureInfo.InvariantCulture, $"job-{i}"), App: null, c, "sha1")).ToList();
        var pull = new PullView("https://github.com/acme/app/pull/1", PullState.Open, "sha1", Mergeable: true, ReviewDecision: null,
            new PullChecks(PullChecksState.Failing, "sha1", [.. runs.Select(static r => r.Name)], Passed: 0, Pending: 0, runs), Labels: [], Base: "main");

        Assert.Equal((true, reason), PrWaitCondition.Decide(pull, openThreads: 0, until));
    }
}
