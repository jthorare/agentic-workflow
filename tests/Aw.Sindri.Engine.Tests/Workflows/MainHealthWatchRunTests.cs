using Aw.Sindri.Client.Adapters;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Memory;
using Aw.Sindri.Features;
using Aw.Sindri.Features.CreateMemory;
using Aw.Sindri.Features.ForgetMemoryFact;
using Aw.Sindri.Features.SearchMemory;
using Aw.Sindri.Features.WriteMemoryFact;
using Aw.Sindri.Infrastructure.Connections;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.DevServer;
using Aw.Sindri.Infrastructure.Workflows.Graphs;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Testing.Memory;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Temporalio.Worker;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// Exercises the real templates/workflows/stock/main-health-watch-v1.yaml through the Temporal <see cref="GraphWorkflow"/> engine,
/// real <see cref="ConnectionToolAdapter"/> projection, real <see cref="StoredJson.Fit"/>, real <see cref="OnlyNewBlock"/>,
/// and real <see cref="WorkflowMemoryPort"/> across offline and online embedder states.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class MainHealthWatchRunTests
{
    private const string ScheduleTrigger = """{"kind":"schedule","scheduledFor":"2026-12-30T23:45:00Z","localDate":"2026-12-30","weekday":"Wednesday"}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Red_transition_creates_one_card_writes_tagged_memory_notifies_once_and_repeat_red_stays_silent_with_empty_embeddings()
    {
        var env = await WatchEnv.Create();
        var bulkyRed = BulkyPayload([
            Run(52880261114, 464695966, "Main build", "fb3fa2a111111111111111111111111111111111", "in_progress", conclusion: null),
            Run(52866263781, 380319716, "CI", "311281e0e4000000000000000000000000000000", "completed", "failure"),
            Run(52866263709, 464695966, "Main build", "311281e0e4000000000000000000000000000000", "completed", "success"),
        ], padTo: 20);
        Assert.True(Encoding.UTF8.GetByteCount(bulkyRed) > NodeRunLimits.PayloadBytes * 3);
        env.Handler.NextBody = bulkyRed;

        await using var rig = await GraphRig.StartAsync(env.Blocks());
        var workflow = await rig.Define(env.Spec);

        var first = await RunTick(rig, workflow, occurrence: 1);
        var pollRow = (await rig.Runs.NodeRuns(first.Id, Token)).Value.Single(static n => n.NodeId.Value == "poll");

        Assert.False(pollRow.Truncated);
        Assert.DoesNotContain("status=completed", Assert.Single(env.Handler.RequestedUris), StringComparison.Ordinal);
        var card = Assert.Single(env.Boards.Cards);
        Assert.Equal("main-ci-red:jthorare/agentic-workflow:311281e", card.LocalKey);
        var fact = Assert.Single(env.Memory.AllFacts);
        Assert.Contains("main-ci-red-active", fact.Tags, StringComparer.Ordinal);
        Assert.Contains("main-ci-red-active:jthorare/agentic-workflow:main", fact.Tags, StringComparer.Ordinal);
        Assert.True(fact.Embedding.IsEmpty);
        _ = Assert.Single(rig.Ports.Notified);
        Assert.Equal(1, rig.Seen.Count);

        var second = await RunTick(rig, workflow, occurrence: 2);

        Assert.False((await rig.NodeOutput(second.Id, "should_notify_red"))!["result"]!.GetValue<bool>());
        _ = Assert.Single(env.Boards.Cards);
        _ = Assert.Single(env.Memory.AllFacts);
        _ = Assert.Single(rig.Ports.Notified);
    }

    [Fact]
    public async Task Partial_green_with_in_progress_or_cancelled_sibling_holds_recovery_then_full_green_recovers_once_and_steady_green_stays_silent()
    {
        var env = await WatchEnv.Create();
        await using var rig = await GraphRig.StartAsync(env.Blocks());
        var workflow = await rig.Define(env.Spec);

        env.Handler.NextBody = TwoRunPayload("aaa1111000000000000000000000000000000000", "completed", "failure", "completed", "success");
        _ = await RunTick(rig, workflow, occurrence: 1);
        _ = Assert.Single(rig.Ports.Notified);
        _ = Assert.Single(env.Memory.AllFacts);

        env.Handler.NextBody = TwoRunPayload("bbb2222000000000000000000000000000000000", "in_progress", conclusion: null, "completed", "success");
        var inProgress = await RunTick(rig, workflow, occurrence: 2);
        Assert.Equal("pending", (await rig.NodeOutput(inProgress.Id, "parse"))!["result"]!["state"]!.GetValue<string>());
        _ = Assert.Single(rig.Ports.Notified);
        _ = Assert.Single(env.Memory.AllFacts);

        env.Handler.NextBody = TwoRunPayload("4e9a90fea3000000000000000000000000000000", "completed", "cancelled", "completed", "success");
        var cancelledSibling = await RunTick(rig, workflow, occurrence: 3);
        Assert.Equal("pending", (await rig.NodeOutput(cancelledSibling.Id, "parse"))!["result"]!["state"]!.GetValue<string>());
        _ = Assert.Single(rig.Ports.Notified);
        _ = Assert.Single(env.Memory.AllFacts);

        env.Handler.NextBody = TwoRunPayload("32cfcaa6a2000000000000000000000000000000", "completed", "success", "completed", "success");
        var recovered = await RunTick(rig, workflow, occurrence: 4);
        Assert.True((await rig.NodeOutput(recovered.Id, "was_red"))!["result"]!.GetValue<bool>());
        Assert.Equal(2, rig.Ports.Notified.Count);
        Assert.Equal("Main CI recovered on 32cfcaa", rig.Ports.Notified[1]);
        Assert.Empty(env.Memory.AllFacts);

        var steadyGreen = await RunTick(rig, workflow, occurrence: 5);
        Assert.False((await rig.NodeOutput(steadyGreen.Id, "was_red"))!["result"]!.GetValue<bool>());
        Assert.Equal(2, rig.Ports.Notified.Count);
    }

    [Fact]
    public async Task Offline_to_online_embedder_recovers_unembedded_red_fact_with_zero_embed_calls_on_green_and_steady_green()
    {
        var env = await WatchEnv.Create(embedderOnline: false);
        await using var rig = await GraphRig.StartAsync(env.Blocks());
        var workflow = await rig.Define(env.Spec);

        env.Handler.NextBody = TwoRunPayload("aaa1111000000000000000000000000000000000", "completed", "failure", "completed", "success");
        _ = await RunTick(rig, workflow, occurrence: 1);
        var redFact = Assert.Single(env.Memory.AllFacts);
        Assert.True(redFact.Embedding.IsEmpty);
        _ = Assert.Single(rig.Ports.Notified);

        env.Embedder.Online = true;
        env.Embedder.ResetCalls();

        env.Handler.NextBody = TwoRunPayload("bbb2222000000000000000000000000000000000", "completed", "success", "completed", "success");
        var recovered = await RunTick(rig, workflow, occurrence: 2);
        Assert.Equal(1, (await rig.NodeOutput(recovered.Id, "clear_red"))!["count"]!.GetValue<int>());
        Assert.True((await rig.NodeOutput(recovered.Id, "was_red"))!["result"]!.GetValue<bool>());
        Assert.Equal(0, env.Embedder.Calls);
        Assert.Equal(2, rig.Ports.Notified.Count);
        Assert.Equal("Main CI recovered on bbb2222", rig.Ports.Notified[1]);
        Assert.Empty(env.Memory.AllFacts);

        var steadyGreen = await RunTick(rig, workflow, occurrence: 3);
        Assert.Equal(0, (await rig.NodeOutput(steadyGreen.Id, "clear_red"))!["count"]!.GetValue<int>());
        Assert.False((await rig.NodeOutput(steadyGreen.Id, "was_red"))!["result"]!.GetValue<bool>());
        Assert.Equal(0, env.Embedder.Calls);
        Assert.Equal(2, rig.Ports.Notified.Count);
    }

    [Fact]
    public async Task Untagged_note_in_memory_stays_intact_and_steady_green_remains_silent()
    {
        var env = await WatchEnv.Create(embedderOnline: true);
        await env.AddNote("Main CI flaky on macOS runner");
        env.Embedder.ResetCalls();
        await using var rig = await GraphRig.StartAsync(env.Blocks());
        var workflow = await rig.Define(env.Spec);

        env.Handler.NextBody = TwoRunPayload("bbb2222000000000000000000000000000000000", "completed", "success", "completed", "success");
        var green1 = await RunTick(rig, workflow, occurrence: 1);
        var green2 = await RunTick(rig, workflow, occurrence: 2);

        Assert.False((await rig.NodeOutput(green1.Id, "was_red"))!["result"]!.GetValue<bool>());
        Assert.False((await rig.NodeOutput(green2.Id, "was_red"))!["result"]!.GetValue<bool>());
        Assert.Equal(0, env.Embedder.Calls);
        Assert.Empty(rig.Ports.Notified);
        Assert.Equal("Main CI flaky on macOS runner", Assert.Single(env.Memory.AllFacts).Text);
    }

    [Fact]
    public async Task Same_sha_re_failure_with_new_run_id_after_recovery_alerts_and_re_arms_red_state()
    {
        var env = await WatchEnv.Create();
        await using var rig = await GraphRig.StartAsync(env.Blocks());
        var workflow = await rig.Define(env.Spec);
        const string sha = "aaa1111000000000000000000000000000000000";

        env.Handler.NextBody = BulkyPayload([Run(101, 380319716, "CI", sha, "completed", "failure")], padTo: 4);
        _ = await RunTick(rig, workflow, occurrence: 1);
        _ = Assert.Single(rig.Ports.Notified);
        _ = Assert.Single(env.Memory.AllFacts);

        env.Handler.NextBody = BulkyPayload([Run(102, 380319716, "CI", sha, "completed", "success")], padTo: 4);
        _ = await RunTick(rig, workflow, occurrence: 2);
        Assert.Equal(2, rig.Ports.Notified.Count);
        Assert.Empty(env.Memory.AllFacts);

        env.Handler.NextBody = BulkyPayload([Run(103, 380319716, "CI", sha, "completed", "failure")], padTo: 4);
        var reFailed = await RunTick(rig, workflow, occurrence: 3);
        Assert.True((await rig.NodeOutput(reFailed.Id, "should_notify_red"))!["result"]!.GetValue<bool>());
        Assert.Equal(3, rig.Ports.Notified.Count);
        Assert.Contains("main-ci-red-active", Assert.Single(env.Memory.AllFacts).Tags, StringComparer.Ordinal);
        Assert.Equal(2, env.Boards.Cards.Count);
        _ = Assert.Single(env.Boards.Cards.Select(static c => c.LocalKey).Distinct(StringComparer.Ordinal));

        var repeatReFail = await RunTick(rig, workflow, occurrence: 4);
        Assert.False((await rig.NodeOutput(repeatReFail.Id, "should_notify_red"))!["result"]!.GetValue<bool>());
        Assert.Equal(3, rig.Ports.Notified.Count);
    }

    [Fact]
    public async Task Stale_null_sibling_and_shadowed_skipped_runs_hold_recovery()
    {
        var env = await WatchEnv.Create();
        await using var rig = await GraphRig.StartAsync(env.Blocks());
        var workflow = await rig.Define(env.Spec);

        env.Handler.NextBody = TwoRunPayload("aaa1111000000000000000000000000000000000", "completed", "failure", "completed", "success");
        _ = await RunTick(rig, workflow, occurrence: 1);
        _ = Assert.Single(rig.Ports.Notified);

        env.Handler.NextBody = TwoRunPayload("bbb2222000000000000000000000000000000000", "completed", "stale", "completed", "success");
        var stale = await RunTick(rig, workflow, occurrence: 2);
        Assert.Equal("pending", (await rig.NodeOutput(stale.Id, "parse"))!["result"]!["state"]!.GetValue<string>());

        env.Handler.NextBody = TwoRunPayload("ccc3333000000000000000000000000000000000", "completed", conclusion: null, "completed", "success");
        var nullConclusion = await RunTick(rig, workflow, occurrence: 3);
        Assert.Equal("pending", (await rig.NodeOutput(nullConclusion.Id, "parse"))!["result"]!["state"]!.GetValue<string>());

        env.Handler.NextBody = BulkyPayload([
            Run(502, 380319716, "CI", "3334444999900000000000000000000000000000", "completed", "skipped"),
            Run(501, 380319716, "CI", "3334444999900000000000000000000000000000", "completed", "failure"),
            Run(500, 464695966, "Main build", "3334444999900000000000000000000000000000", "completed", "success"),
        ], padTo: 4);
        var shadowedSkipped = await RunTick(rig, workflow, occurrence: 4);
        var parsedSkipped = (await rig.NodeOutput(shadowedSkipped.Id, "parse"))!["result"]!.AsObject();
        Assert.Equal("red", parsedSkipped["state"]!.GetValue<string>());
        Assert.True(parsedSkipped["isRed"]!.GetValue<bool>());
        Assert.False(parsedSkipped["isGreen"]!.GetValue<bool>());
        Assert.DoesNotContain(rig.Ports.Notified, static title => title.StartsWith("Main CI recovered", StringComparison.Ordinal));
        Assert.NotEmpty(env.Memory.AllFacts);
    }

    [Fact]
    public async Task Green_repo_does_not_clear_another_repos_red_state_or_emit_false_recovery()
    {
        var env = await WatchEnv.Create();
        await using var rig = await GraphRig.StartAsync(env.Blocks());
        var apiSpec = WatchEnv.LoadSpec(env.BoardId, "acme", "api");
        var webSpec = WatchEnv.LoadSpec(env.BoardId, "acme", "web");
        var apiWorkflow = (WorkflowId.From("WF-00000000000000000000000000000011"), WorkflowSlug.From("main-health-watch-api"));
        var webWorkflow = (WorkflowId.From("WF-00000000000000000000000000000012"), WorkflowSlug.From("main-health-watch-web"));
        _ = (await rig.Workflows.Create(apiWorkflow.Item1, apiWorkflow.Item2, apiSpec, "owner", Token)).Value;
        _ = (await rig.Workflows.Create(webWorkflow.Item1, webWorkflow.Item2, webSpec, "owner", Token)).Value;

        env.Handler.NextBody = TwoRunPayload("aaa1111000000000000000000000000000000000", "completed", "failure", "completed", "success", "acme/api");
        _ = await RunTick(rig, apiWorkflow, occurrence: 1);
        var apiFact = Assert.Single(env.Memory.AllFacts);
        Assert.Contains("main-ci-red-active", apiFact.Tags, StringComparer.Ordinal);
        Assert.Contains("main-ci-red-active:acme/api:main", apiFact.Tags, StringComparer.Ordinal);
        _ = Assert.Single(rig.Ports.Notified);

        env.Handler.NextBody = TwoRunPayload("bbb2222000000000000000000000000000000000", "completed", "success", "completed", "success", "acme/web");
        var webGreen = await RunTick(rig, webWorkflow, occurrence: 1);
        Assert.Equal(0, (await rig.NodeOutput(webGreen.Id, "clear_red"))!["count"]!.GetValue<int>());
        Assert.False((await rig.NodeOutput(webGreen.Id, "was_red"))!["result"]!.GetValue<bool>());
        _ = Assert.Single(rig.Ports.Notified);
        _ = Assert.Single(env.Memory.AllFacts);

        env.Handler.NextBody = TwoRunPayload("ccc3333000000000000000000000000000000000", "completed", "success", "completed", "success", "acme/api");
        var apiRecovered = await RunTick(rig, apiWorkflow, occurrence: 2);
        Assert.Equal(1, (await rig.NodeOutput(apiRecovered.Id, "clear_red"))!["count"]!.GetValue<int>());
        Assert.True((await rig.NodeOutput(apiRecovered.Id, "was_red"))!["result"]!.GetValue<bool>());
        Assert.Equal(2, rig.Ports.Notified.Count);
        Assert.Equal("Main CI recovered on ccc3333", rig.Ports.Notified[1]);
        Assert.Empty(env.Memory.AllFacts);
    }

    [Fact]
    public async Task Mid_run_notify_red_failure_retries_on_next_tick_and_recovery_clears_active_tag_once()
    {
        var env = await WatchEnv.Create();
        await using var rig = await NotifyFaultRig.StartAsync(env);

        env.Handler.NextBody = TwoRunPayload("aaa1111000000000000000000000000000000000", "completed", "failure", "completed", "success");
        rig.Notify.FailNext = true;
        Assert.Equal(WorkflowRunStatus.Failed, (await rig.Tick(occurrence: 1)).Status);
        Assert.Equal(0, rig.Seen.Count);
        Assert.Empty(rig.Notify.Posted);

        Assert.Equal(WorkflowRunStatus.Succeeded, (await rig.Tick(occurrence: 2)).Status);
        Assert.Equal(1, rig.Seen.Count);
        _ = Assert.Single(rig.Notify.Posted);
        _ = Assert.Single(env.Boards.Cards.Select(static c => c.LocalKey).Distinct(StringComparer.Ordinal));

        Assert.Equal(WorkflowRunStatus.Succeeded, (await rig.Tick(occurrence: 3)).Status);
        _ = Assert.Single(rig.Notify.Posted);

        env.Handler.NextBody = TwoRunPayload("bbb2222000000000000000000000000000000000", "completed", "success", "completed", "success");
        Assert.Equal(WorkflowRunStatus.Succeeded, (await rig.Tick(occurrence: 4)).Status);
        Assert.Equal(2, rig.Notify.Posted.Count);
        Assert.Equal("Main CI recovered on bbb2222", rig.Notify.Posted[1]);
        Assert.Empty(env.Memory.AllFacts);

        Assert.Equal(WorkflowRunStatus.Succeeded, (await rig.Tick(occurrence: 5)).Status);
        Assert.Equal(2, rig.Notify.Posted.Count);
    }

    [Fact]
    public async Task A_failed_scheduled_run_files_a_card_and_stays_red_behind_newer_green_pushes_until_that_workflow_passes()
    {
        var env = await WatchEnv.Create();
        await using var rig = await GraphRig.StartAsync(env.Blocks());
        var workflow = await rig.Define(env.Spec);
        var failedWatch = On("schedule", Run(601, 700000001, "Main watch", "aaa1111000000000000000000000000000000000", "completed", "failure"));
        var oldBuild = Run(600, 464695966, "Main build", "aaa1111000000000000000000000000000000000", "completed", "success");
        var greenPush = Run(602, 464695966, "Main build", "bbb2222000000000000000000000000000000000", "completed", "success");

        env.Handler.NextBody = BulkyPayload([greenPush, failedWatch, oldBuild], padTo: 4);
        _ = await RunTick(rig, workflow, occurrence: 1);

        var card = Assert.Single(env.Boards.Cards);
        Assert.Equal("main-ci-red:jthorare/agentic-workflow:aaa1111", card.LocalKey);
        Assert.Equal("Main CI red on aaa1111: Main watch (failure)", Assert.Single(rig.Ports.Notified));

        var secondPush = Run(603, 464695966, "Main build", "ccc3333000000000000000000000000000000000", "completed", "success");
        env.Handler.NextBody = BulkyPayload([secondPush, greenPush, failedWatch, oldBuild], padTo: 5);
        _ = await RunTick(rig, workflow, occurrence: 2);
        _ = Assert.Single(rig.Ports.Notified);
        _ = Assert.Single(env.Memory.AllFacts);

        var passedWatch = On("schedule", Run(604, 700000001, "Main watch", "ccc3333000000000000000000000000000000000", "completed", "success"));
        env.Handler.NextBody = BulkyPayload([passedWatch, secondPush, greenPush, failedWatch, oldBuild], padTo: 6);
        _ = await RunTick(rig, workflow, occurrence: 3);
        Assert.Equal(["Main CI red on aaa1111: Main watch (failure)", "Main CI recovered on ccc3333"], rig.Ports.Notified);
        Assert.Empty(env.Memory.AllFacts);
    }

    [Fact]
    public async Task A_second_failure_names_both_commits_and_fixing_it_does_not_alert_again_for_the_first()
    {
        var env = await WatchEnv.Create();
        await using var rig = await GraphRig.StartAsync(env.Blocks());
        var workflow = await rig.Define(env.Spec);
        var failedWatch = On("schedule", Run(601, 700000001, "Main watch", "aaa1111000000000000000000000000000000000", "completed", "failure"));
        var failedBuild = Run(602, 464695966, "Main build", "bbb2222000000000000000000000000000000000", "completed", "failure");

        env.Handler.NextBody = BulkyPayload([failedBuild, failedWatch], padTo: 4);
        _ = await RunTick(rig, workflow, occurrence: 1);
        Assert.Equal("Main CI red on bbb2222: Main build, Main watch on aaa1111 (2 failed)", Assert.Single(rig.Ports.Notified));

        var fixedBuild = Run(603, 464695966, "Main build", "ccc3333000000000000000000000000000000000", "completed", "success");
        env.Handler.NextBody = BulkyPayload([fixedBuild, failedBuild, failedWatch], padTo: 4);
        var stillRed = await RunTick(rig, workflow, occurrence: 2);
        Assert.Equal("red", await State(rig, stillRed));
        _ = Assert.Single(rig.Ports.Notified);
    }

    [Fact]
    public async Task A_rerun_of_an_older_failure_holds_recovery_while_it_runs()
    {
        var env = await WatchEnv.Create();
        await using var rig = await GraphRig.StartAsync(env.Blocks());
        var workflow = await rig.Define(env.Spec);
        var rerun = On("schedule", Run(601, 700000001, "Main watch", "aaa1111000000000000000000000000000000000", "in_progress", conclusion: null));
        rerun["run_attempt"] = 2;
        var greenPush = Run(602, 464695966, "Main build", "bbb2222000000000000000000000000000000000", "completed", "success");

        env.Handler.NextBody = BulkyPayload([greenPush, rerun], padTo: 4);

        Assert.Equal("pending", await State(rig, await RunTick(rig, workflow, occurrence: 1)));
    }

    [Theory]
    [InlineData("pull_request")]
    [InlineData("workflow_dispatch")]
    public async Task An_older_failure_that_no_push_or_schedule_started_does_not_turn_main_red(string trigger)
    {
        var env = await WatchEnv.Create();
        await using var rig = await GraphRig.StartAsync(env.Blocks());
        var workflow = await rig.Define(env.Spec);
        var other = On(trigger, Run(601, 700000002, "Test branch", "aaa1111000000000000000000000000000000000", "completed", "failure"));
        var greenPush = Run(602, 464695966, "Main build", "bbb2222000000000000000000000000000000000", "completed", "success");

        env.Handler.NextBody = BulkyPayload([greenPush, other], padTo: 4);

        Assert.Equal("green", await State(rig, await RunTick(rig, workflow, occurrence: 1)));
    }

    [Fact]
    public async Task A_full_page_of_runs_fits_the_payload_limit()
    {
        var env = await WatchEnv.Create();
        await using var rig = await GraphRig.StartAsync(env.Blocks());
        var workflow = await rig.Define(env.Spec);
        env.Handler.NextBody = BulkyPayload([Run(2000, 464695966, "Main build", "bbb2222000000000000000000000000000000000", "completed", "success")], padTo: 60);

        var run = await RunTick(rig, workflow, occurrence: 1);

        Assert.Contains("per_page=60", Assert.Single(env.Handler.RequestedUris), StringComparison.Ordinal);
        Assert.False((await rig.Runs.NodeRuns(run.Id, Token)).Value.Single(static n => n.NodeId.Value == "poll").Truncated);
        Assert.Equal("green", await State(rig, run));
    }

    private static async Task<string> State(GraphRig rig, WorkflowRun run) =>
        (await rig.NodeOutput(run.Id, "parse"))!["result"]!["state"]!.GetValue<string>();

    private static JsonObject On(string trigger, JsonObject run)
    {
        run["event"] = trigger;
        return run;
    }

    private static string TwoRunPayload(string sha, string ciStatus, string? conclusion, string buildStatus, string buildConclusion, string repoFullName = "jthorare/agentic-workflow") =>
        BulkyPayload([
            Run(202, 464695966, "Main build", sha, buildStatus, buildConclusion, repoFullName),
            Run(201, 380319716, "CI", sha, ciStatus, conclusion, repoFullName),
        ], padTo: 4, repoFullName);

    private static async Task<WorkflowRun> RunTick(GraphRig rig, (WorkflowId Id, WorkflowSlug Slug) workflow, int occurrence)
    {
        var run = await rig.Final((await rig.Trigger(workflow, occurrence, GraphConcurrency.OnePerWorkflow, ScheduleTrigger)).RunId);
        Assert.True(run.Status == WorkflowRunStatus.Succeeded, run.Error);
        return run;
    }

    private static JsonObject Run(long id, long workflowId, string name, string headSha, string status, string? conclusion, string repoFullName = "jthorare/agentic-workflow") => new()
    {
        ["id"] = id,
        ["workflow_id"] = workflowId,
        ["name"] = name,
        ["display_title"] = "main commit",
        ["head_sha"] = headSha,
        ["head_branch"] = "main",
        ["event"] = "push",
        ["status"] = status,
        ["conclusion"] = conclusion,
        ["html_url"] = string.Create(CultureInfo.InvariantCulture, $"https://github.com/{repoFullName}/actions/runs/{id}"),
        ["created_at"] = "2026-12-30T23:08:11Z",
        ["updated_at"] = "2026-12-30T23:12:45Z",
        ["run_number"] = 4821,
        ["run_attempt"] = 1,
        ["repository"] = new JsonObject
        {
            ["full_name"] = repoFullName,
            ["url"] = $"https://api.github.com/repos/{repoFullName}",
            ["owner"] = new JsonObject { ["login"] = "jthorare", ["bio"] = new string('r', 4000) },
        },
        ["head_repository"] = new JsonObject { ["full_name"] = repoFullName, ["urls"] = new string('h', 4000) },
        ["actor"] = new JsonObject { ["login"] = "jthorare", ["bio"] = new string('a', 4000) },
        ["head_commit"] = new JsonObject { ["id"] = headSha, ["message"] = new string('m', 4000) },
    };

    private static string BulkyPayload(IReadOnlyList<JsonObject> headRuns, int padTo, string repoFullName = "jthorare/agentic-workflow")
    {
        var runs = new JsonArray([.. headRuns.Select(static run => run.DeepClone())]);
        for (var i = headRuns.Count; i < padTo; i++)
        {
            runs.Add(Run(1000 - i, 380319716, "CI", string.Create(CultureInfo.InvariantCulture, $"old{i:D4}000000000000000000000000000000000"), "completed", "success", repoFullName));
        }

        return new JsonObject { ["total_count"] = runs.Count, ["workflow_runs"] = runs }.ToJsonString();
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "templates", "workflows", "stock")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Could not locate repository root holding templates/workflows/stock");
    }

    private sealed class WatchEnv
    {
        private readonly WriteMemoryFactService _writeFact;

        private WatchEnv(BoardId boardId, GraphSpec spec, ScriptedGitHubHandler handler, ConnectionToolAdapter connections, FakeBoardWritePort boards, InMemoryMemoryStore memory, CountingEmbedder embedder, WriteMemoryFactService writeFact, WorkflowMemoryPort memoryPort)
        {
            BoardId = boardId;
            Spec = spec;
            Handler = handler;
            Connections = connections;
            Boards = boards;
            Memory = memory;
            Embedder = embedder;
            _writeFact = writeFact;
            MemoryPort = memoryPort;
        }

        public BoardId BoardId { get; }

        public GraphSpec Spec { get; }

        public ScriptedGitHubHandler Handler { get; }

        public ConnectionToolAdapter Connections { get; }

        public FakeBoardWritePort Boards { get; }

        public InMemoryMemoryStore Memory { get; }

        public CountingEmbedder Embedder { get; }

        public WorkflowMemoryPort MemoryPort { get; }

        public async Task AddNote(string text, params string[] tags) =>
            _ = (await _writeFact.Handle(new WriteMemoryFactRequest("main-health-watch", text, tags.Length > 0 ? tags : null, ExpiresAt: null, Provenance: null), Token)).Value;

        public IReadOnlyList<IGraphBlock> Blocks() =>
        [
            new ScheduleBlock(),
            new CallToolBlock(NoToolkits.Instance, Connections),
            new CodeBlock(new InProcessCodePort()),
            new BoardCardUpsertBlock(Boards),
            .. GraphBlockRegistry.MemoryBlocks(MemoryPort),
        ];

        public static async Task<WatchEnv> Create(bool embedderOnline = false)
        {
            var boards = new FakeBoardWritePort();
            var board = (await boards.CreateBoard(new BoardToCreate("Work", Repo: "jthorare/agentic-workflow"), Token)).Value;
            var spec = LoadSpec(board.BoardId);

            var handler = new ScriptedGitHubHandler();
            var http = new HttpClient(handler, disposeHandler: false);
            var connStore = new InMemoryConnectionStore();
            var secrets = new FakeConnectionSecrets();
            var name = ConnectionName.Parse("github:default").Value;
            var pointer = secrets.Store(name, new TokenSet("ghp_test_token_0001", RefreshToken: null, ExpiresAt: null)).Value;
            _ = (await connStore.Upsert(ConnectionSamples.Oauth(name) with { Kind = ConnectionKind.OAuth, Preset = "github", SecretPointer = pointer }, Token)).Value;
            var connections = new ConnectionToolAdapter(connStore, secrets, new McpConnectionClient(http), http, new RedactingScrubber(Redactor.Default));

            var clock = new FakeTimeProvider(KnownInstants.Epoch);
            var ids = new SequentialIdGenerator();
            var callers = new AsyncLocalCallerContextAccessor(ids);
            var probe = new FakeProcessProbe();
            var ledger = new InMemorySindriStore(clock, probe);
            var held = new HeldLease();
            held.Hold((await ledger.Acquire(probe.Self(), Token)).Value);
            var memory = new InMemoryMemoryStore();
            var embedder = new CountingEmbedder { Online = embedderOnline };
            var scrubber = new PassThroughScrubber();
            _ = (await new CreateMemoryService(memory, scrubber, clock, callers).Handle(new CreateMemoryRequest("main-health-watch", Description: null), Token)).Value;
            var events = new MemoryEvents(held, ledger, new EventFactory(EventScope.ControlPlane, clock, ids, SliceHarness.Json, callers), clock);
            var views = new InMemoryViewStore(SliceHarness.Json);
            var writeFact = new WriteMemoryFactService(memory, embedder, scrubber, clock, ids, callers, views);
            var memoryPort = new WorkflowMemoryPort(
                new SearchMemoryService(memory, embedder, clock),
                writeFact,
                new ForgetMemoryFactService(memory, clock, events, callers, views),
                callers,
                new InMemoryWorkflowRunStore(clock),
                clock);
            return new WatchEnv(board.BoardId, spec, handler, connections, boards, memory, embedder, writeFact, memoryPort);
        }

        public static GraphSpec LoadSpec(BoardId boardId, string owner = "jthorare", string repo = "agentic-workflow")
        {
            var path = Path.Combine(FindRepoRoot(), "templates", "workflows", "stock", "main-health-watch-v1.yaml");
            var yaml = File.ReadAllText(path)
                .Replace("REPLACE_OWNER", owner, StringComparison.Ordinal)
                .Replace("REPLACE_REPO", repo, StringComparison.Ordinal)
                .Replace("REPLACE_BOARD_ID", boardId.Value, StringComparison.Ordinal);
            var json = new YamlToJsonConverter().Convert(yaml);
            Assert.True(json.IsSuccess, json.IsError ? json.Error.ToString() : null);
            var parsed = GraphJson.Parse(json.Value);
            Assert.True(parsed.IsSuccess, parsed.IsError ? parsed.Error.ToString() : null);
            return parsed.Value;
        }
    }

    private sealed class NotifyFaultRig : IAsyncDisposable
    {
        private readonly SindriTimeSkippingServer _server;
        private readonly InMemoryWorkflowRunStore _runs;
        private readonly GraphRunStarter _starter;
        private readonly TemporalWorker _worker;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;
        private readonly (WorkflowId Id, WorkflowSlug Slug) _workflow;

        private NotifyFaultRig(SindriTimeSkippingServer server, InMemoryWorkflowRunStore runs, GraphRunStarter starter, TemporalWorker worker, FaultingNotifyPort notify, GraphTestBlocks.MemorySeen seen, (WorkflowId Id, WorkflowSlug Slug) workflow)
        {
            _server = server;
            _runs = runs;
            _starter = starter;
            _worker = worker;
            Notify = notify;
            Seen = seen;
            _workflow = workflow;
            _loop = _worker.ExecuteAsync(_stop.Token);
        }

        public FaultingNotifyPort Notify { get; }

        public GraphTestBlocks.MemorySeen Seen { get; }

        public static async Task<NotifyFaultRig> StartAsync(WatchEnv env)
        {
            var server = new SindriTimeSkippingServer();
            await server.InitializeAsync();
            var clock = new FakeTimeProvider(KnownInstants.Epoch);
            var runs = new InMemoryWorkflowRunStore(clock);
            var workflows = new InMemoryWorkflowStore(clock);
            var seen = new GraphTestBlocks.MemorySeen();
            var notify = new FaultingNotifyPort();
            var registry = new GraphBlockRegistry([new ConditionBlock(), new OnlyNewBlock(seen), new NotifyBlock(notify), .. env.Blocks()]);
            var probe = new FakeProcessProbe();
            var ledger = new InMemorySindriStore(clock, probe);
            var held = new HeldLease();
            held.Hold((await ledger.Acquire(probe.Self(), Token)).Value);
            var ids = new SequentialIdGenerator();
            var mirror = new GraphMirror(ledger, held, new EventFactory(EventScope.ControlPlane, clock, ids, SliceHarness.Json, new AsyncLocalCallerContextAccessor(ids)));
            const string queue = "main-health-watch-fault";
            var starter = new GraphRunStarter(runs, new TemporalGraphRunLauncher(_ => ValueTask.FromResult(Results.Success(server.Environment.Client)), queue), mirror, clock, NullLogger<GraphRunStarter>.Instance);
            var worker = new TemporalWorker(server.Environment.Client, new TemporalWorkerOptions(queue)
                .AddWorkflow<GraphWorkflow>()
                .AddWorkflow<GraphIterationWorkflow>()
                .AddAllActivities(new GraphRunActivities(runs, workflows, starter, mirror))
                .AddAllActivities(new GraphBlockActivities(registry, runs, workflows)));
            var id = WorkflowId.From("WF-00000000000000000000000000000009");
            var slug = WorkflowSlug.From("main-health-watch-fault");
            _ = (await workflows.Create(id, slug, env.Spec, "owner", Token)).Value;
            return new NotifyFaultRig(server, runs, starter, worker, notify, seen, (id, slug));
        }

        public async Task<WorkflowRun> Tick(int occurrence)
        {
            var started = (await _starter.Start(new GraphStartRequest(_workflow.Id, _workflow.Slug, Revision: 1, occurrence, ScheduleTrigger, GraphConcurrency.OnePerWorkflow), Token)).Value;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
            limit.CancelAfter(TimeSpan.FromSeconds(30));
            while (true)
            {
                var run = (await _runs.Get(started.RunId, limit.Token)).Value;
                if (run.Status is WorkflowRunStatus.Succeeded or WorkflowRunStatus.Failed or WorkflowRunStatus.Cancelled)
                {
                    return run;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(50), limit.Token);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            try
            {
                await _loop;
            }
            catch (OperationCanceledException)
            {
                // expected on stop
            }

            _worker.Dispose();
            _stop.Dispose();
            await _server.DisposeAsync();
        }
    }

    private sealed class FaultingNotifyPort : INotifyPort
    {
        public bool FailNext { get; set; }

        public List<string> Posted { get; } = [];

        public ValueTask<Result<Unit>> Post(NotifySource source, string title, string? body, CancellationToken cancellationToken)
        {
            if (FailNext)
            {
                FailNext = false;
                return ValueTask.FromResult(Results.Failure<Unit>(SindriErrors.GraphBlockFailed.With("injected notify failure")));
            }

            Posted.Add(title);
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }
    }

    private sealed class ScriptedGitHubHandler : HttpMessageHandler
    {
        public string NextBody { get; set; } = """{"total_count":0,"workflow_runs":[]}""";

        public List<string> RequestedUris { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestedUris.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(NextBody, Encoding.UTF8, "application/json"),
            });
        }
    }

    private sealed class CountingEmbedder : IMemoryEmbedder
    {
        private static readonly float[] _unitVector = [1f, 0f, 0f, 0f];

        public bool Online { get; set; }

        public int Calls { get; private set; }

        public void ResetCalls() => Calls = 0;

        public ValueTask<MemoryEmbedding> Embed(IReadOnlyList<string> texts, CancellationToken cancellationToken)
        {
            Calls++;
            if (!Online)
            {
                return ValueTask.FromResult(MemoryEmbedding.Unavailable("embedder offline"));
            }

            ReadOnlyMemory<float>[] vectors = [.. texts.Select(static _ => (ReadOnlyMemory<float>)_unitVector)];
            return ValueTask.FromResult(MemoryEmbedding.Of(vectors, model: "test-embed:1"));
        }
    }
}
