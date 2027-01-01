using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows.Activities;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>Runs the real `templates/workflows/stock/empirical-researcher-v1.yaml` on the engine, with the blocks of <see cref="StockTemplateEnv"/>.</summary>
[Lane(TestLane.Integration)]
public sealed class EmpiricalResearcherRunTests
{
    private const string ScheduleTrigger = """{"kind":"schedule","scheduledFor":"2026-12-30T10:00:00Z","localDate":"2026-12-30","weekday":"Wednesday"}""";
    private const string ZeroClusterJson = """{"scannedSources":["git","reviews"],"workflowSource":"skipped","windowDays":14,"minScore":3,"clusterCount":0,"topClusterId":null,"topTopic":null,"topCluster":null,"clusters":[]}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Zero_cluster_payload_exits_silently_and_truncated_stdout_fails_loudly()
    {
        var env = await StockTemplateEnv.Create("empirical-researcher-v1.yaml", "empirical-research", embedderOnline: false);
        await using var rig = await GraphRig.StartAsync(env.Agents, env.Blocks());
        var workflow = await rig.Define(env.LoadSpec("acme-api"));

        env.Commands.Next = new CommandGateRun(0, ZeroClusterJson, string.Empty);
        var silent = await RunTick(rig, workflow, occurrence: 1);
        Assert.Equal(WorkflowRunStatus.Succeeded, silent.Status);
        Assert.Empty(env.Agents.Launches);
        Assert.Empty(env.Boards.Cards);
        Assert.Empty(rig.Ports.Notified);

        env.Commands.Next = new CommandGateRun(0, """(cut) {"clusterCount":1,"topClusterId":"c7a1f3e2"}""", string.Empty);
        var truncated = await RunTick(rig, workflow, occurrence: 2);
        Assert.Equal(WorkflowRunStatus.Failed, truncated.Status);
        var parseRow = (await rig.Runs.NodeRuns(truncated.Id, Token)).Value.Single(static n => n.NodeId.Value == "parse");
        Assert.Equal(NodeRunStatus.Failed, parseRow.Status);
        Assert.Empty(env.Agents.Launches);
    }

    [Fact]
    public async Task Offline_keyword_fallback_suppresses_repeat_cluster_without_blocking_novel_clusters_in_same_repo()
    {
        var env = await StockTemplateEnv.Create("empirical-researcher-v1.yaml", "empirical-research", embedderOnline: false);
        await using var rig = await GraphRig.StartAsync(env.Agents, env.Blocks());
        var workflow = await rig.Define(env.LoadSpec("acme-api"));

        env.Commands.Next = new CommandGateRun(0, ClusterPayload("c7a1f3e2", "SQLite WAL timeout reverts"), string.Empty);
        var first = await RunSkillTick(rig, env.Agents, workflow, occurrence: 1, ProposedEnd("c7a1f3e2", "lint", "/state/research/c7a1f3e2.md"));
        Assert.Equal(WorkflowRunStatus.Succeeded, first.Status);
        Assert.Equal("research-acme-api-c7a1f3e2", Assert.Single(env.Boards.Cards).LocalKey);
        Assert.Equal("/state/research/c7a1f3e2.md", Assert.Single(env.Boards.Links).Reference);
        Assert.Equal(BoardCardLinkKind.Evidence, Assert.Single(env.Boards.Links).Kind);
        _ = Assert.Single(env.Memory.AllFacts);
        _ = Assert.Single(rig.Ports.Notified);

        var repeat = await RunTick(rig, workflow, occurrence: 2);
        Assert.Equal(WorkflowRunStatus.Succeeded, repeat.Status);
        Assert.Equal(NodeRunStatus.Skipped, (await rig.Runs.NodeRuns(repeat.Id, Token)).Value.Single(static n => n.NodeId.Value == "dedup").Status);
        _ = Assert.Single(env.Agents.Launches);

        env.Commands.Next = new CommandGateRun(0, ClusterPayload("9b4e10aa", "Flaky migration lock retries"), string.Empty);
        var novel = await RunSkillTick(rig, env.Agents, workflow, occurrence: 3, ProposedEnd("9b4e10aa", "test", "/state/research/9b4e10aa.md"));
        Assert.Equal(WorkflowRunStatus.Succeeded, novel.Status);
        Assert.Equal(2, env.Agents.Launches.Count);
        Assert.Equal(2, env.Boards.Cards.Count);
        Assert.Equal(2, rig.Ports.Notified.Count);
    }

    [Fact]
    public async Task Offline_write_then_online_embedder_suppresses_via_only_new_while_other_repo_is_not_suppressed()
    {
        var env = await StockTemplateEnv.Create("empirical-researcher-v1.yaml", "empirical-research", embedderOnline: false);
        await using var rig = await GraphRig.StartAsync(env.Agents, env.Blocks());
        var apiWorkflow = await rig.Define(env.LoadSpec("acme-api"));
        var webId = WorkflowId.From("WF-00000000000000000000000000000002");
        var webSlug = WorkflowSlug.From("research-web");
        _ = (await rig.Workflows.Create(webId, webSlug, env.LoadSpec("acme-web"), "owner", Token)).Value;
        var webWorkflow = (webId, webSlug);

        env.Commands.Next = new CommandGateRun(0, ClusterPayload("c7a1f3e2", "SQLite WAL timeout reverts"), string.Empty);
        var first = await RunSkillTick(rig, env.Agents, apiWorkflow, occurrence: 1, ProposedEnd("c7a1f3e2", "lint", "/state/research/c7a1f3e2.md"));
        Assert.Equal(WorkflowRunStatus.Succeeded, first.Status);
        Assert.True(Assert.Single(env.Memory.AllFacts).Embedding.IsEmpty);

        env.Embedder.Online = true;
        var repeatOnline = await RunTick(rig, apiWorkflow, occurrence: 2);
        Assert.Equal(WorkflowRunStatus.Succeeded, repeatOnline.Status);
        Assert.Equal(0, (await rig.NodeOutput(repeatOnline.Id, "dedup"))!["count"]!.GetValue<int>());
        _ = Assert.Single(env.Agents.Launches);

        env.Embedder.Online = false;
        var otherRepo = await RunSkillTick(rig, env.Agents, webWorkflow, occurrence: 3, ProposedEnd("c7a1f3e2", "lint", "/state/web/c7a1f3e2.md"));
        Assert.Equal(WorkflowRunStatus.Succeeded, otherRepo.Status);
        Assert.Equal(2, env.Agents.Launches.Count);
        Assert.Contains(env.Boards.Cards, static c => c.LocalKey == "research-acme-web-c7a1f3e2");
    }

    [Fact]
    public async Task Duplicate_and_clean_outcomes_record_cooldown_without_card_or_notification_and_suppress_next_tick()
    {
        var env = await StockTemplateEnv.Create("empirical-researcher-v1.yaml", "empirical-research", embedderOnline: false);
        await using var rig = await GraphRig.StartAsync(env.Agents, env.Blocks());
        var workflow = await rig.Define(env.LoadSpec("acme-api"));

        env.Commands.Next = new CommandGateRun(0, ClusterPayload("dup11111", "Covered analyzer rule"), string.Empty);
        var dupRun = await RunSkillTick(rig, env.Agents, workflow, occurrence: 1, DismissedEnd("duplicate"));
        Assert.Equal(WorkflowRunStatus.Succeeded, dupRun.Status);
        Assert.Empty(env.Boards.Cards);
        Assert.Empty(rig.Ports.Notified);
        Assert.Contains(env.Memory.AllFacts, static f => f.Text.Contains("acme-api:dup11111", StringComparison.Ordinal));

        var dupRepeat = await RunTick(rig, workflow, occurrence: 2);
        Assert.Equal(WorkflowRunStatus.Succeeded, dupRepeat.Status);
        _ = Assert.Single(env.Agents.Launches);

        env.Commands.Next = new CommandGateRun(0, ClusterPayload("cln22222", "Already resolved on main"), string.Empty);
        var cleanRun = await RunSkillTick(rig, env.Agents, workflow, occurrence: 3, DismissedEnd("clean"));
        Assert.Equal(WorkflowRunStatus.Succeeded, cleanRun.Status);
        Assert.Empty(env.Boards.Cards);
        Assert.Empty(rig.Ports.Notified);
        Assert.Equal(2, env.Agents.Launches.Count);

        var cleanRepeat = await RunTick(rig, workflow, occurrence: 4);
        Assert.Equal(WorkflowRunStatus.Succeeded, cleanRepeat.Status);
        Assert.Equal(2, env.Agents.Launches.Count);
    }

    private static async Task<WorkflowRun> RunTick(GraphRig rig, (WorkflowId Id, WorkflowSlug Slug) workflow, int occurrence)
    {
        var started = await rig.Trigger(workflow, occurrence, GraphConcurrency.OnePerWorkflow, ScheduleTrigger);
        return await rig.Final(started.RunId, TimeSpan.FromMinutes(2));
    }

    private static async Task<WorkflowRun> RunSkillTick(GraphRig rig, FakeAgentNodeRuntime agents, (WorkflowId Id, WorkflowSlug Slug) workflow, int occurrence, SkillNodeEnded ended)
    {
        var started = await rig.Trigger(workflow, occurrence, GraphConcurrency.OnePerWorkflow, ScheduleTrigger);
        await agents.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        agents.EndSkill(ended);
        return await rig.Final(started.RunId, TimeSpan.FromMinutes(2));
    }

    private static SkillNodeEnded ProposedEnd(string clusterId, string actionKind, string proposalPath) =>
        new(
            AgentSessionState.Live,
            "proposed",
            new JsonObject
            {
                ["clusterId"] = clusterId,
                ["actionKind"] = actionKind,
                ["proposalPath"] = proposalPath,
            }.ToJsonString(),
            Failure: null);

    private static SkillNodeEnded DismissedEnd(string outcome) =>
        new(AgentSessionState.Live, outcome, new JsonObject { ["outcome"] = outcome }.ToJsonString(), Failure: null);

    private static string ClusterPayload(string id, string topic) =>
        new JsonObject
        {
            ["scannedSources"] = new JsonArray("git", "reviews"),
            ["workflowSource"] = "views.db",
            ["windowDays"] = 14,
            ["minScore"] = 3,
            ["clusterCount"] = 1,
            ["topClusterId"] = id,
            ["topTopic"] = topic,
            ["topCluster"] = new JsonObject
            {
                ["clusterId"] = id,
                ["topic"] = topic,
                ["summary"] = "Verified cross-signal friction cluster",
                ["paths"] = new JsonArray("src/store.cs"),
            },
            ["clusters"] = new JsonArray(),
        }.ToJsonString();
}
