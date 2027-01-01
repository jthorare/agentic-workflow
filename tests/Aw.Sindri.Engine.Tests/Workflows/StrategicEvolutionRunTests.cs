using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows.Activities;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>Runs the real `templates/workflows/stock/strategic-evolution-v1.yaml` on the engine.</summary>
[Lane(TestLane.Integration)]
public sealed class StrategicEvolutionRunTests
{
    private const string ScheduleTrigger = """{"kind":"schedule","scheduledFor":"2026-12-30T11:00:00Z","localDate":"2026-12-30","weekday":"Wednesday"}""";
    private const string Lock = "7685f651c38e";
    private const string Rule = "3e1f284c5a7c";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_proposal_files_one_card_on_its_lens_board_and_the_next_day_audits_the_next_theme()
    {
        var env = await Env(embedderOnline: true);
        await using var rig = await GraphRig.StartAsync(env.Agents, env.Blocks());
        var workflow = await rig.Define(Spec(env));
        env.Commands.Next = Report(Lock, Rule);

        var first = await Audit(rig, env, workflow, occurrence: 1, Proposed("speed", "Run single-project tests\n outside the build lock"));
        Assert.Equal(WorkflowRunStatus.Succeeded, first.Status);
        var card = Assert.Single(env.Boards.Cards);
        Assert.Equal($"strategic-acme-api-{Lock}", card.LocalKey);
        Assert.Equal("Strategic (speed): Run single-project tests outside the build lock", card.Title);
        Assert.Equal("/state/research/strategic.md", Assert.Single(env.Boards.Links).Reference);
        _ = Assert.Single(rig.Ports.Notified);
        var fact = Assert.Single(env.Memory.AllFacts);
        Assert.Contains($"acme-api:{Lock} ", fact.Text, StringComparison.Ordinal);
        Assert.Equal(TimeSpan.FromDays(14), fact.ExpiresAt - fact.CreatedAt);

        // The fake embedder gives every fact the same vector, so without the theme's tag the second fact would merge into the first.
        // The fake agent repeats its first answer.
        var second = await Tick(rig, workflow, occurrence: 2);
        Assert.Equal(WorkflowRunStatus.Succeeded, second.Status);
        Assert.Contains(env.Boards.Cards, static c => c.LocalKey == $"strategic-acme-api-{Rule}");
        Assert.Equal(2, env.Memory.AllFacts.Count);

        var third = await Tick(rig, workflow, occurrence: 3);
        Assert.Equal(WorkflowRunStatus.Succeeded, third.Status);
        Assert.Equal(2, env.Agents.Launches.Count);
        Assert.Equal(2, rig.Ports.Notified.Count);
    }

    [Theory]
    [InlineData("speed", "SPEED_BOARD_ID")]
    [InlineData("deletion", "DELETION_BOARD_ID")]
    [InlineData("guidance", "GUIDANCE_BOARD_ID")]
    [InlineData("autonomy", "AUTONOMY_BOARD_ID")]
    public async Task Each_lens_files_its_card_on_its_own_board(string lens, string placeholder)
    {
        var env = await Env(embedderOnline: false);
        await using var rig = await GraphRig.StartAsync(env.Agents, env.Blocks());
        var workflow = await rig.Define(Spec(env));
        env.Commands.Next = Report(Lock);

        var run = await Audit(rig, env, workflow, occurrence: 1, Proposed(lens, "Do less"));

        Assert.Equal(WorkflowRunStatus.Succeeded, run.Status);
        Assert.Equal(env.BoardPlaceholders[placeholder], Assert.Single(env.Boards.Cards).Board);
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("clean")]
    public async Task A_dismissed_theme_starts_its_cooldown_without_a_card_or_a_message(string outcome)
    {
        var env = await Env(embedderOnline: false);
        await using var rig = await GraphRig.StartAsync(env.Agents, env.Blocks());
        var workflow = await rig.Define(Spec(env));
        env.Commands.Next = Report(Lock);

        var run = await Audit(rig, env, workflow, occurrence: 1, Ended(outcome, new JsonObject { ["outcome"] = outcome }));
        var repeat = await Tick(rig, workflow, occurrence: 2);

        Assert.Equal((WorkflowRunStatus.Succeeded, WorkflowRunStatus.Succeeded), (run.Status, repeat.Status));
        Assert.Empty(env.Boards.Cards);
        Assert.Empty(rig.Ports.Notified);
        _ = Assert.Single(env.Agents.Launches);
        Assert.EndsWith(outcome, Assert.Single(env.Memory.AllFacts).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_lens_fails_the_run_and_starts_no_cooldown()
    {
        var env = await Env(embedderOnline: false);
        await using var rig = await GraphRig.StartAsync(env.Agents, env.Blocks());
        var workflow = await rig.Define(Spec(env));
        env.Commands.Next = Report(Lock);

        var run = await Audit(rig, env, workflow, occurrence: 1, Proposed("vibes", "Be better"));

        Assert.Equal(WorkflowRunStatus.Failed, run.Status);
        Assert.Empty(env.Boards.Cards);
        Assert.Empty(env.Memory.AllFacts);
    }

    [Fact]
    public async Task Without_a_signal_no_agent_starts_and_a_broken_report_fails_the_run()
    {
        var env = await Env(embedderOnline: false);
        await using var rig = await GraphRig.StartAsync(env.Agents, env.Blocks());
        var workflow = await rig.Define(Spec(env));

        env.Commands.Next = Report();
        Assert.Equal(WorkflowRunStatus.Succeeded, (await Tick(rig, workflow, occurrence: 1)).Status);

        string[] broken =
        [
            "(cut) {}",
            "[]",
            """{"schemaVersion":2,"signals":[]}""",
            """{"schemaVersion":1}""",
            """{"schemaVersion":1,"signals":[{"id":"a"}]}""",
        ];
        for (var i = 0; i < broken.Length; i++)
        {
            env.Commands.Next = new CommandGateRun(0, broken[i], string.Empty);
            Assert.Equal(WorkflowRunStatus.Failed, (await Tick(rig, workflow, occurrence: i + 2)).Status);
        }

        Assert.Empty(env.Agents.Launches);
        Assert.Empty(rig.Ports.Notified);

        env.Commands.Next = new CommandGateRun(2, string.Empty, "usage");
        Assert.Equal(WorkflowRunStatus.Succeeded, (await Tick(rig, workflow, occurrence: 20)).Status);
        _ = Assert.Single(rig.Ports.Notified);
    }

    private static async Task<StockTemplateEnv> Env(bool embedderOnline)
    {
        var env = await StockTemplateEnv.Create("strategic-evolution-v1.yaml", "strategic-evolution", embedderOnline);
        foreach (var lens in (string[])["SPEED", "DELETION", "GUIDANCE", "AUTONOMY"])
        {
            env.BoardPlaceholders[$"{lens}_BOARD_ID"] = (await env.Boards.CreateBoard(new BoardToCreate(lens, Repo: "acme/api"), Token)).Value.BoardId;
        }

        return env;
    }

    private static GraphSpec Spec(StockTemplateEnv env) => env.LoadSpec("acme-api");

    private static CommandGateRun Report(params string[] signalIds) =>
        new(0, new JsonObject
        {
            ["schemaVersion"] = 1,
            ["signalCount"] = signalIds.Length,
            ["signals"] = new JsonArray([.. signalIds.Select(static id => (JsonNode)new JsonObject
            {
                ["id"] = id,
                ["family"] = "drag",
                ["kind"] = "hotspot",
                ["subject"] = $"src/{id}.cs",
                ["severity"] = "high",
                ["summary"] = "9 commits, \"2 reverts\"",
            })]),
        }.ToJsonString(), string.Empty);

    private static SkillNodeEnded Proposed(string lens, string title) =>
        Ended("proposed", new JsonObject { ["lens"] = lens, ["title"] = title, ["proposalPath"] = "/state/research/strategic.md" });

    private static SkillNodeEnded Ended(string outcome, JsonObject outputs) =>
        new(AgentSessionState.Live, outcome, outputs.ToJsonString(), Failure: null);

    private static async Task<WorkflowRun> Tick(GraphRig rig, (WorkflowId Id, WorkflowSlug Slug) workflow, int occurrence)
    {
        var started = await rig.Trigger(workflow, occurrence, GraphConcurrency.OnePerWorkflow, ScheduleTrigger);
        return await rig.Final(started.RunId, TimeSpan.FromMinutes(2));
    }

    private static async Task<WorkflowRun> Audit(
        GraphRig rig,
        StockTemplateEnv env,
        (WorkflowId Id, WorkflowSlug Slug) workflow,
        int occurrence,
        SkillNodeEnded ended)
    {
        var started = await rig.Trigger(workflow, occurrence, GraphConcurrency.OnePerWorkflow, ScheduleTrigger);
        await env.Agents.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        env.Agents.EndSkill(ended);
        return await rig.Final(started.RunId, TimeSpan.FromMinutes(2));
    }
}
