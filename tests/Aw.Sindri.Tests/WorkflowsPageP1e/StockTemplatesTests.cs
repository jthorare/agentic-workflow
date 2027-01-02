using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Features.ListWorkflowTemplates;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Tests.Graph.Blocks;
using Aw.Sindri.Tests.Toolkits;
using static Aw.Sindri.Tests.Graph.GraphFixtures;

namespace Aw.Sindri.Tests.WorkflowsPageP1e;

/// <summary>
/// Templates A, B and C (Workflows page spec §4.1, E7, E13, #3193). B's comment and C's issue steps are 'call_tool' on the github connection. Readings the spec leaves open, taken closest to its text: A is trigger "PR opened" -> an agent review -> notify (3 steps);
/// B is trigger "issue labelled" -> a Prompt plan -> a comment step (3 steps); C is a nightly schedule -> a check -> If red -> open an issue (4 steps). All need 'connection:github'.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class StockTemplatesTests
{
    private static GraphBlockRegistry Registry() => GraphBlockRegistry.Standard(
        new BlockFakes.RecordingNotifyPort(), new BlockFakes.ScriptedModelPort("{}"),
        more: [new CallToolBlock(new FakeRunningToolkits([]), new NoConnections()), new BoardCardBlock(views: null!, ledger: null!, progress: null!), new AskOwnerBlock(null!, TimeProvider.System),
            .. GraphBlockRegistry.PrReviewBlocks(null!, new FakePullRequests(["github.com"]), null!), .. GraphBlockRegistry.ProofBlocks(null!, null!), .. GraphBlockRegistry.BoardWriteBlocks(null!), .. GraphBlockRegistry.BoardWakeBlocks(null!)]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_templates_service_lists_A_then_B_then_C_with_trigger_step_count_needs_and_no_last_run()
    {
        var result = await new ListWorkflowTemplatesService().Handle(new ListWorkflowTemplatesRequest(), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var rows = result.Value.Templates;
        Assert.Equal(["A", "B", "C", "D"], rows.Select(static t => t.Id), StringComparer.Ordinal);
        Assert.Equal(["Review every PR", "Plan a labelled issue", "Watch main, open an issue on red", "Deterministic proof gate"], rows.Select(static t => t.Title), StringComparer.Ordinal);
        Assert.Equal(["github.pr.opened", "github.issue.labeled", "schedule", "manual"], rows.Select(static t => t.Trigger), StringComparer.Ordinal);
        Assert.Equal([3, 3, 4, 19], rows.Select(static t => t.Steps));
        Assert.All(rows, t =>
        {
            Assert.Equal(t.Id == "D" ? [] : ["connection:github"], t.Needs);
            Assert.Null(t.LastRunAt);
        });
    }

    [Fact]
    public async Task The_templates_service_lists_every_template_a_workflow_can_be_made_from()
    {
        var result = await new ListWorkflowTemplatesService().Handle(new ListWorkflowTemplatesRequest(), Token);

        var starters = result.Value.Starters;
        Assert.Equal(GraphTemplates.All.Select(static t => t.Name), starters.Select(static t => t.Name), StringComparer.Ordinal);
        Assert.Equal(GraphTemplates.All.Select(static t => t.Spec.Name), starters.Select(static t => t.Title), StringComparer.Ordinal);
        Assert.Equal(GraphTemplates.All.Select(static t => t.Description), starters.Select(static t => t.Description), StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_starters_come_in_the_order_a_person_reads_them()
    {
        var result = await new ListWorkflowTemplatesService().Handle(new ListWorkflowTemplatesRequest(), Token);

        Assert.Equal(
            ["weekday-check", "daily-digest", "manual-notify", "hello-sindri", "pr-review", "pr-failed-logs", "board-project-stage", "board-plan-build", "board-pr-follow-up", "deterministic-proof-gate", "stage-board-close-proof", "board-auto-fill",
                "steering-miner", "steering-miner-payload", "skill-proposer", "review-learning-v1", "toolkit-maintenance-v1"],
            result.Value.Starters.Select(static t => t.Name), StringComparer.Ordinal);
    }

    [Fact]
    public async Task No_two_starters_have_the_same_title()
    {
        var result = await new ListWorkflowTemplatesService().Handle(new ListWorkflowTemplatesRequest(), Token);

        Assert.Distinct(result.Value.Starters.Select(static t => t.Title), StringComparer.Ordinal);
    }

    [Fact]
    public async Task No_starter_shows_its_machine_name_as_its_title()
    {
        var result = await new ListWorkflowTemplatesService().Handle(new ListWorkflowTemplatesRequest(), Token);

        Assert.Empty(result.Value.Starters.Where(static t => string.Equals(t.Title, t.Name, StringComparison.Ordinal)).Select(static t => t.Name));
    }

    [Theory]
    [InlineData("board-project-stage")]
    [InlineData("board-plan-build")]
    [InlineData("board-pr-follow-up")]
    public void A_board_starter_says_what_to_fill_in_first(string name) =>
        Assert.Contains("REPLACE_OWNER/REPLACE_REPO", GraphTemplates.Find(name)!.Description, StringComparison.Ordinal);

    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    [InlineData("C")]
    [InlineData("D")]
    public void A_template_has_one_trigger_and_every_node_type_is_a_block_the_catalog_knows(string id)
    {
        var template = StockTemplates.Find(id);

        Assert.NotNull(template);
        var catalog = Registry().Types;
        Assert.Equal(1, template.Spec.Nodes.Count(n => catalog[n.Type].IsTrigger));
        Assert.All(template.Spec.Nodes, n => Assert.True(catalog.ContainsKey(n.Type), $"template {id} uses unknown block '{n.Type}'"));
    }

    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    [InlineData("C")]
    [InlineData("D")]
    public void A_template_validates_clean_as_a_draft_with_the_blocks_it_needs(string id)
    {
        var template = StockTemplates.Find(id);

        Assert.NotNull(template);
        var catalog = Registry().Types;
        var validation = Validator(blocks: catalog).Validate(template.Spec, GraphMode.Draft);

        // The one thing a template leaves for the person is the repo of an agent step; anything else blocking is a defect in the template.
        var unexpected = validation.Blocking.Where(static f => !(f.Code == "GRAPH-CONFIG-001" && f.Field == "config.repo"));
        Assert.Empty(unexpected.Select(static f => f.ToString()));
        Assert.DoesNotContain(validation.Findings, static f => f.Code.StartsWith("GRAPH-BLOCK-", StringComparison.Ordinal));
    }

    // #7655: the plan template has a fan-out to three reviewers, and every reference after it must still be one the validator takes
    [Fact]
    public void The_plan_template_with_its_committee_validates_clean_as_a_draft()
    {
        var blocks = new Dictionary<string, IGraphBlockType>(Registry().Types, StringComparer.Ordinal) { ["code"] = new CodeBlock(runner: null!) };   // why: validation never runs it
        var validation = Validator(blocks: blocks).Validate(GraphTemplates.Find("board-plan-build")!.Spec, GraphMode.Draft);

        Assert.Empty(validation.Blocking.Select(static f => f.ToString()));
    }

    [Fact]
    public void The_proof_gate_calls_no_model_and_asks_only_the_owner()
    {
        var template = StockTemplates.Find("D")!;

        Assert.Empty(template.Needs);
        Assert.Equal(template.Spec.Nodes.Select(static n => n.Type), GraphTemplates.Find("deterministic-proof-gate")!.Spec.Nodes.Select(static n => n.Type), StringComparer.Ordinal);
        Assert.Empty(template.Spec.Nodes.Select(static n => n.Type).Intersect(["prompt", "run_agent", "run_skill", "call_tool"], StringComparer.Ordinal));
        Assert.All(template.Spec.Nodes.Where(static n => n.Type == "ask_owner"), static n => Assert.True(AskOwnerBlock.HumanOnlyOf(n.Config)));
    }

    [Fact]
    public void The_proof_gate_never_tells_the_agent_about_a_broken_command_and_never_moves_a_card_that_is_not_proven()
    {
        var spec = StockTemplates.Find("D")!.Spec;

        var broken = Reached(spec, spec.Edges.Single(static e => e.From.Value == "prove" && e.Output == "tool_error").To.Value);
        var failed = Reached(spec, spec.Edges.Single(static e => e.From.Value == "prove" && e.Output == "unproven").To.Value);

        Assert.DoesNotContain("wake_agent", broken);
        Assert.Contains("wake_agent", failed);
        var ends = broken.Union(failed, StringComparer.Ordinal).Where(id => spec.Edges.All(e => e.From.Value != id)).Select(id => spec.Nodes.Single(n => n.Id.Value == id));
        Assert.All(ends, static n => Assert.Equal(("run_outcome", "stopped"), (n.Type, n.Config["kind"]!.GetValue<string>())));
        Assert.Equal(["skip", "start", "told"], spec.Edges.Where(static e => e.From.Value == "wake_agent").Select(static e => e.Output!).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    private static HashSet<string> Reached(GraphSpec spec, string from)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var next = new Queue<string>([from]);
        while (next.TryDequeue(out var id))
        {
            if (seen.Add(id))
            {
                foreach (var edge in spec.Edges.Where(e => e.From.Value == id))
                {
                    next.Enqueue(edge.To.Value);
                }
            }
        }

        return seen;
    }

    private sealed class NoConnections : IConnectionToolPort
    {
        public ValueTask<Result<IReadOnlyList<ConnectionTool>>> ListTools(string connection, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Failure<IReadOnlyList<ConnectionTool>>(SindriErrors.ConnectionNotFound.With($"no connection '{connection}'")));

        public ValueTask<Result<string>> Call(string connection, string tool, string argumentsJson, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Failure<string>(SindriErrors.ConnectionNotFound.With($"no connection '{connection}'")));
    }
}
