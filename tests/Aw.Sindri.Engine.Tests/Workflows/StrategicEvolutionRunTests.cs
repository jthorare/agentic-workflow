using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows.Activities;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>Runs the real `templates/workflows/stock/strategic-evolution-v1.yaml` on the engine.</summary>
[Lane(TestLane.Integration)]
public sealed class StrategicEvolutionRunTests
{
    private const string Lock = "7685f651c38e";
    private const string Rule = "3e1f284c5a7c";
    private const string ProposalPath = "/state/research/strategic-7685f651c38e-2026-12-30.md";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_proposal_files_one_card_on_its_lens_board_and_the_next_day_audits_the_next_theme()
    {
        var env = await Env(embedderOnline: true);
        await using var rig = await GraphRig.StartAsync(env.Agents, env.Blocks());
        var workflow = await rig.Define(Spec(env));
        env.Commands.Next = Report(Lock, Rule);

        var first = await env.Audit(rig, workflow, occurrence: 1, Proposed("speed", "Run single-project tests\n outside the build lock"));
        Assert.Equal(WorkflowRunStatus.Succeeded, first.Status);
        var card = Assert.Single(env.Boards.Cards);
        Assert.Equal("acme-api-strategic-7685f651c38e-2026-12-30", card.LocalKey);
        Assert.Equal("Strategic (speed): Run single-project tests outside the build lock", card.Title);
        Assert.Equal(ProposalPath, Assert.Single(env.Boards.Links).Reference);
        _ = Assert.Single(rig.Ports.Notified);
        Assert.Equal(TimeSpan.FromDays(3), Lifetime(env, $"Strategic attempt acme-api:{Lock} "));
        Assert.Equal(TimeSpan.FromDays(14), Lifetime(env, $"Strategic theme acme-api:{Lock} "));

        // The fake embedder gives every fact the same vector, so without their own tags these facts would merge.
        // The fake agent repeats its first answer.
        var second = await StockTemplateEnv.Tick(rig, workflow, occurrence: 2);
        Assert.Equal(WorkflowRunStatus.Succeeded, second.Status);
        Assert.Equal(TimeSpan.FromDays(14), Lifetime(env, $"Strategic theme acme-api:{Rule} "));
        Assert.Equal(4, env.Memory.AllFacts.Count);

        var third = await StockTemplateEnv.Tick(rig, workflow, occurrence: 3);
        Assert.Equal(WorkflowRunStatus.Succeeded, third.Status);
        Assert.Equal(2, env.Agents.Launches.Count);
        Assert.Equal(2, rig.Ports.Notified.Count);
    }

    [Fact]
    public async Task A_proposal_that_another_card_holds_reuses_that_card_and_still_starts_the_cooldown()
    {
        // strategic-evolution@1:2: an agent had filed the same file by hand, on another board.
        var env = await Env(embedderOnline: false);
        var byHand = (await env.Boards.UpsertCard(new BoardCardToUpsert(env.BoardId, "Filed by hand", LocalKey: "by-hand"), Token)).Value.CardId;
        _ = (await env.Boards.LinkCard(new BoardCardToLink(byHand, BoardCardLinkKind.Evidence, ProposalPath), Token)).Value;
        await using var rig = await GraphRig.StartAsync(env.Agents, env.Blocks());
        var workflow = await rig.Define(Spec(env));
        env.Commands.Next = Report(Lock);

        var run = await env.Audit(rig, workflow, occurrence: 1, Proposed("deletion", "Drop the local build"));
        var nextDay = await StockTemplateEnv.Tick(rig, workflow, occurrence: 2);

        Assert.Equal((WorkflowRunStatus.Succeeded, WorkflowRunStatus.Succeeded), (run.Status, nextDay.Status));
        Assert.Equal("by-hand", Assert.Single(env.Boards.Cards).LocalKey);
        _ = Assert.Single(env.Boards.Links);
        Assert.Equal(byHand.Value, (await rig.NodeOutput(run.Id, "card"))!["cardId"]!.GetValue<string>());
        Assert.Equal(TimeSpan.FromDays(14), Lifetime(env, $"Strategic theme acme-api:{Lock} "));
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

        var run = await env.Audit(rig, workflow, occurrence: 1, Proposed(lens, "Do less"));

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

        var run = await env.Audit(rig, workflow, occurrence: 1, Ended(outcome, new JsonObject { ["outcome"] = outcome }));
        var repeat = await StockTemplateEnv.Tick(rig, workflow, occurrence: 2);

        Assert.Equal((WorkflowRunStatus.Succeeded, WorkflowRunStatus.Succeeded), (run.Status, repeat.Status));
        Assert.Empty(env.Boards.Cards);
        Assert.Empty(rig.Ports.Notified);
        _ = Assert.Single(env.Agents.Launches);
        Assert.Equal(TimeSpan.FromDays(14), Lifetime(env, $"Strategic theme acme-api:{Lock} "));
    }

    [Fact]
    public async Task A_theme_whose_run_fails_rests_for_3_days_and_the_next_theme_gets_its_turn()
    {
        var env = await Env(embedderOnline: false);
        await using var rig = await GraphRig.StartAsync(env.Agents, env.Blocks());
        var workflow = await rig.Define(Spec(env));
        env.Commands.Next = Report(Lock, Rule);

        // The fake agent repeats its first answer, so both runs fail on the unknown lens.
        var first = await env.Audit(rig, workflow, occurrence: 1, Proposed("vibes", "Be better"));
        var second = await StockTemplateEnv.Tick(rig, workflow, occurrence: 2);

        Assert.Equal((WorkflowRunStatus.Failed, WorkflowRunStatus.Failed), (first.Status, second.Status));
        Assert.Empty(env.Boards.Cards);
        Assert.Equal(2, env.Memory.AllFacts.Count);
        Assert.Equal(TimeSpan.FromDays(3), Lifetime(env, $"Strategic attempt acme-api:{Lock} "));
        Assert.Equal(TimeSpan.FromDays(3), Lifetime(env, $"Strategic attempt acme-api:{Rule} "));
    }

    [Fact]
    public async Task Without_a_signal_no_agent_starts_and_a_broken_report_fails_the_run()
    {
        var env = await Env(embedderOnline: false);
        await using var rig = await GraphRig.StartAsync(env.Agents, env.Blocks());
        var workflow = await rig.Define(Spec(env));

        env.Commands.Next = Report();
        Assert.Equal(WorkflowRunStatus.Succeeded, (await StockTemplateEnv.Tick(rig, workflow, occurrence: 1)).Status);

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
            Assert.Equal(WorkflowRunStatus.Failed, (await StockTemplateEnv.Tick(rig, workflow, occurrence: i + 2)).Status);
        }

        Assert.Empty(env.Agents.Launches);
        Assert.Empty(rig.Ports.Notified);

        env.Commands.Next = new CommandGateRun(2, string.Empty, "usage");
        Assert.Equal(WorkflowRunStatus.Succeeded, (await StockTemplateEnv.Tick(rig, workflow, occurrence: 20)).Status);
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

    private static TimeSpan? Lifetime(StockTemplateEnv env, string start)
    {
        var fact = Assert.Single(env.Memory.AllFacts, f => f.Text.StartsWith(start, StringComparison.Ordinal));
        return fact.ExpiresAt - fact.CreatedAt;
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
        Ended("proposed", new JsonObject { ["lens"] = lens, ["title"] = title, ["proposalPath"] = ProposalPath });

    private static SkillNodeEnded Ended(string outcome, JsonObject outputs) =>
        new(AgentSessionState.Live, outcome, outputs.ToJsonString(), Failure: null);
}
