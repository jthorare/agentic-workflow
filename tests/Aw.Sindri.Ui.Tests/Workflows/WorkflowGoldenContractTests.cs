using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Workflows;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>The app's workflow records read every field of the workflow goldens Sindri serves (#2258 PR 8a, PR 17 part 1), field for field.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowGoldenContractTests
{
    private static T Read<T>(string slug, string scenario)
        where T : class
    {
        var read = AwJson.Deserialize<T>(Encoding.UTF8.GetBytes(GoldenFiles.Api(slug, scenario)), SindriApiClient.Json);
        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : string.Empty);
        return read.Value;
    }

    [Fact]
    public void The_app_DTOs_read_every_workflow_golden_Sindri_serves()
    {
        var list = Read<WorkflowList>("workflows", "list-two");
        Assert.Equal(["morning-check", "weekly-report"], list.Workflows.Select(w => w.Slug), StringComparer.Ordinal);
        Assert.Equal((1, 1, "owner"), (list.Workflows[0].ActiveRevision, list.Workflows[0].LatestRevision, list.Workflows[0].ChangedBy));
        Assert.Null(list.Workflows[1].ActiveRevision);
        Assert.Empty(Read<WorkflowList>("workflows", "list-empty").Workflows);

        // includeArchived (#2702): the same two rows, the archived one marked.
        var held = Read<WorkflowList>("workflows", "list-include-archived").Workflows;
        Assert.Equal(["morning-check:", "weekly-report:True"], [.. held.Select(w => w.Slug + ":" + w.Archived)], StringComparer.Ordinal);

        var one = Read<WorkflowView>("workflows-slug", "found");
        Assert.Equal(("WF-00000000000000000000000000000001", "morning-check", "Morning check", 1, 1, 2), (one.Id, one.Slug, one.Name, one.Revision, one.ActiveRevision, one.LatestRevision));
        Assert.Equal(("owner", "session:golden"), (one.CreatedBy, one.ChangedBy));
        Assert.Null(one.ArchivedAt);
        Assert.Equal(2, one.Spec.GetProperty("nodes").GetArrayLength());
        NodePositionView[] positions = [new("start", 0, 0), new("agent", 280, 0)];
        Assert.Equal(positions, one.Positions);

        var runs = Read<WorkflowRunList>("workflows-slug-runs", "list-three");
        Assert.Equal(("morning-check", 3), (runs.Slug, runs.Runs.Count));
        Assert.Equal(("morning-check@1:2", 1, "failed", "schedule", "node 'agent' failed"), (runs.Runs[1].Id, runs.Runs[1].Revision, runs.Runs[1].Status, runs.Runs[1].Trigger, runs.Runs[1].Error));
        Assert.Null(runs.Runs[0].EndedAt);
        Assert.Empty(Read<WorkflowRunList>("workflows-slug-runs", "list-empty").Runs);

        var run = Read<WorkflowRunView>("workflow-runs-run", "finished");
        Assert.Equal(("morning-check@1:1", "morning-check", 1, "succeeded"), (run.Id, run.Slug, run.Revision, run.Status));
        Assert.Equal("manual", run.Trigger!.Value.GetProperty("kind").GetString());
        Assert.Equal("no drift", run.Outputs!.Value.GetProperty("summary").GetString());
        Assert.True(run.Error is null && run.ItemId is null);
        Assert.Equal(["start", "agent"], run.Nodes.Select(n => n.Node), StringComparer.Ordinal);   // graph order (#3307)
        Assert.Equal((0, "succeeded", false), (run.Nodes[1].ItemIndex, run.Nodes[1].Status, run.Nodes[1].Truncated));
        Assert.Null(run.Nodes[1].Error);
        Assert.Equal("Look for drift", run.Nodes[1].Input!.Value.GetProperty("prompt").GetString());
        Assert.Equal("no drift", run.Nodes[1].Output!.Value.GetProperty("text").GetString());
        Assert.Null(run.Nodes[0].Input);
        Assert.Equal(new WorkflowRunTokens(Used: 0, Budget: null), run.Tokens);
    }

    [Fact]
    public void A_running_run_has_no_outputs_and_a_node_without_output_yet()
    {
        var run = Read<WorkflowRunView>("workflow-runs-run", "running");

        Assert.True(run.Status == "running" && run.Outputs is null && run.EndedAt is null);
        Assert.Null(run.Nodes[1].Output);
        Assert.Equal(JsonValueKind.Object, run.Nodes[1].Input!.Value.ValueKind);
    }

    [Fact]
    public void A_failed_node_run_reads_its_failure_field_for_field()
    {
        var run = Read<WorkflowRunView>("workflow-runs-run", "failed");

        var agent = run.Nodes.Single(n => n.Node == "agent");
        var failure = agent.Failure;
        Assert.NotNull(failure);
        Assert.Equal(("SND-LAUNCH-003", "Check the repos", "Choose an agent", "sindri profile set workflow.agent.target <id>"), (failure.Code, failure.Step, failure.FixLabel, failure.FixCommand));
        Assert.StartsWith("The agent for step Check the repos", failure.Sentence, StringComparison.Ordinal);
        Assert.Equal((null, agent.Error), (failure.SecondaryLabel, failure.Detail));
        Assert.Null(failure.CalledRun);   // served as null for a failure that is not a called run's end (#4672)
        Assert.Null(run.Nodes.Single(n => n.Node == "start").Failure);
    }

    [Fact]
    public void A_called_run_that_ended_on_its_budget_and_its_parent_read_the_two_shapes_apart()
    {
        // #4693: one seeding, two reads. The parent's failure names the run it called and the budget is not its own; the called run is the one over its budget
        var parent = Read<WorkflowRunView>("workflow-runs-run", "called-over-budget-parent");
        var called = Read<WorkflowRunView>("workflow-runs-run", "called-over-budget");

        var call = parent.Nodes.Single(n => n.Node == "call").Failure;
        Assert.NotNull(call);
        Assert.Equal(("SND-GRAPH-102", "Run workflow", "Open that run", null, called.Id), (call.Code, call.Step, call.FixLabel, call.FixCommand, call.CalledRun));
        Assert.Equal("The run it called failed. A step didn't start: the run used its whole token budget.", call.Sentence);
        Assert.Equal(new WorkflowRunTokens(Used: 0, Budget: null, OverBudget: false), parent.Tokens);

        var refused = called.Nodes.Single(n => n.Node == "ask_more").Failure;
        Assert.NotNull(refused);
        Assert.Equal(("SND-GRAPH-135", "Ask more", "Raise the budget", null), (refused.Code, refused.Step, refused.FixLabel, refused.CalledRun));
        Assert.Equal(("nightly@1:1", "nightly", "workflow_call"), (called.Id, called.Slug, called.TriggerKind));
        Assert.Equal(new WorkflowRunTokens(Used: 548, Budget: 100, OverBudget: true), called.Tokens);
    }

    [Fact]
    public void A_re_runs_read_marks_the_copied_step_restored_and_the_step_that_ran_again_not()
    {
        // #4785: the golden "rerun-restored" (run 2 re-ran run 1 from 'agent'; 'start' was copied)
        var run = Read<WorkflowRunView>("workflow-runs-run", "rerun-restored");

        Assert.Equal(("morning-check@1:2", "rerun"), (run.Id, run.Trigger!.Value.GetProperty("kind").GetString()));
        Assert.Equal([("start", true), ("agent", false)], run.Nodes.Select(static n => (n.Node, n.Restored)));
    }

    [Fact]
    public void The_routes_escape_a_run_ids_at_sign_and_colon()
    {
        Assert.Equal(("/sindri/workflows", "/sindri/workflows/morning-check", "/sindri/workflows/morning-check/runs", "/sindri/workflow-runs/morning-check%401%3A1"),
            (WorkflowRoutes.List(), WorkflowRoutes.One("morning-check"), WorkflowRoutes.Runs("morning-check"), WorkflowRoutes.Run("morning-check@1:1")));
    }

    [Fact]
    public void The_write_routes_escape_the_slug()
    {
        Assert.Equal(("/sindri/workflows/morning-check/ops", "/sindri/workflows/morning-check/activate", "/sindri/workflows/morning-check/pause", "/sindri/workflows/blocks"),
            (WorkflowRoutes.Ops("morning-check"), WorkflowRoutes.Activate("morning-check"), WorkflowRoutes.Pause("morning-check"), WorkflowRoutes.Blocks()));
    }

    [Fact]
    public void The_app_DTOs_read_the_pause_and_archive_goldens()
    {
        var paused = Read<WorkflowPaused>("workflows-slug-pause", "paused");
        Assert.Equal(("morning-check", 1), (paused.Slug, paused.LatestRevision));

        var archived = Read<WorkflowArchived>("workflows-slug", "archived");
        Assert.Equal(("morning-check", DateTimeOffset.Parse("2026-01-01T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture)), (archived.Slug, archived.ArchivedAt));
        Assert.Equal((0, 0L), (archived.RunsKept, archived.BytesFreed));
        Assert.Empty(archived.ResourcesStayed);
    }

    [Fact]
    public void The_write_bodies_send_every_field_even_when_null()
    {
        var activate = Encoding.UTF8.GetString(AwJson.Serialize(new ActivateWorkflowBody(Revision: null), SindriApiClient.Json));
        var ops = Encoding.UTF8.GetString(AwJson.Serialize(new ApplyWorkflowOpsBody(2, JsonDocument.Parse("[{\"op\":\"remove_node\",\"node\":\"a\"}]").RootElement), SindriApiClient.Json));

        Assert.Equal("{\"revision\":null,\"ifLatest\":false,\"untestedOk\":false}", activate);
        Assert.Equal("{\"baseRevision\":2,\"ops\":[{\"op\":\"remove_node\",\"node\":\"a\"}]}", ops);
    }

    [Fact]
    public void The_block_list_reads_the_served_groups_titles_and_config_fields()
    {
        var read = Read<WorkflowBlockList>("workflows-blocks", "listed");

        Assert.Equal(["Triggers", "Data", "AI", "Logic", "Outputs"], read.Groups.Select(g => g.Group), StringComparer.Ordinal);
        var manual = read.Groups[0].Blocks.Single(b => b.Type == "manual");
        Assert.Equal(("When called", true), (manual.Title, manual.IsTrigger));
        Assert.Equal("start", manual.ExampleSpec!.Value.GetProperty("nodes")[0].GetProperty("id").GetString());
        Assert.Equal(["prompt", "run_agent", "run_skill"], read.Groups[2].Blocks.Select(b => b.Type), StringComparer.Ordinal);
        var prompt = read.Groups[2].Blocks[0];
        Assert.Equal(("prompt", "text", true), (prompt.Config[0].Name, prompt.Config[0].Type, prompt.Config[0].Required));
        Assert.False(string.IsNullOrEmpty(prompt.Config[0].Caption), "a field is served with its caption");
        var cron = read.Groups[0].Blocks.Single(b => b.Type == "schedule").Config.Single(f => f.Name == "cron");
        Assert.Equal(("Runs at", "0 7 * * 1-5", "Every weekday at 7:00"), (cron.Caption, cron.Presets![0].Value, cron.Presets[0].Label));
        Assert.Equal("Summarize {{search.facts}}", prompt.ExampleConfig!.Value.GetProperty("prompt").GetString());
        Assert.Equal(["board_card", "pr_failed_checks", "pr_head", "http", "board_list_cards", "memory_search", "pr_review_report", "skill_catalog", "call_tool", "transcript_batch", "transcript_turns", "workflow_result"], read.Groups[1].Blocks.Select(b => b.Type), StringComparer.Ordinal);
        Assert.Equal(["invariant_gate", "proof_evaluate", "code", "collect", "for_each", "memory_forget", "condition", "only_new", "memory_write", "run_workflow", "schedule_once", "wait", "pr_wait"], read.Groups[3].Blocks.Select(b => b.Type), StringComparer.Ordinal);
        Assert.Equal(["triage_answer", "ask_owner", "board_create", "create_item", "board_card_link", "board_card_merge", "linear_move_state", "board_card_move", "open_draft_pr", "run_outcome", "command_gate", "meta_gate_run", "notify", "board_settle", "board_card_upsert", "board_card_wake"], read.Groups[4].Blocks.Select(b => b.Type), StringComparer.Ordinal);
    }

    [Fact]
    public void The_write_answers_read_slug_revision_and_spec_hash()
    {
        var applied = Read<WorkflowOpsApplied>("workflows-slug-ops", "ops-applied");
        var activated = Read<WorkflowActivated>("workflows-slug-activate", "activated");

        Assert.Equal(("morning-check", 2), (applied.Slug, applied.Revision));
        Assert.StartsWith("sha256:", applied.SpecHash, StringComparison.Ordinal);
        Assert.Equal(("morning-check", 1), (activated.Slug, activated.Revision));
    }
}
