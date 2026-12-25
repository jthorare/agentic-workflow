using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.ListWorkflows;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.ListWorkflows;

/// <summary>Issue 3683, the list rows: trigger in words, state, last run, next run, the 10-run strip, "Needs a look" and the header counts. The clock reads Sat 14 Nov 2026 10:42 UTC, as the design frames do.</summary>
[Lane(TestLane.Unit)]
public sealed class ListWorkflowsRowTests
{
    private static readonly DateTimeOffset _now = new(2026, 11, 14, 10, 42, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(_now);
    private readonly InMemoryWorkflowStore _workflows;
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly ListWorkflowsService _service;

    public ListWorkflowsRowTests()
    {
        _workflows = new InMemoryWorkflowStore(_clock);
        _runs = new InMemoryWorkflowRunStore(_clock);
        _service = new ListWorkflowsService(_workflows, _runs, _clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("manual", null, "By hand")]
    [InlineData("schedule", "0 7 * * 1-5", "Every weekday 7:00")]
    [InlineData("schedule", "*/20 * * * *", "Every 20 min")]
    public async Task A_row_says_its_trigger_in_words(string type, string? cron, string words)
    {
        _ = await Create(1, "w", type, cron);

        var row = (await _service.Handle(new ListWorkflowsRequest(), Token)).Value.Workflows.Single();

        Assert.Equal(words, row.Trigger);
    }

    // The list says a schedule in the box's own zone, as the next run does: the cron's words are read in its zone and shifted into the local one, the days with them.
    [Theory]
    [InlineData("0 7 * * 1-5", "UTC", -8, "Sun\u2013Thu 23:00")]   // 7:00 UTC is 23:00 the evening before: every weekday becomes Sunday to Thursday
    [InlineData("0 7 * * 1-5", "UTC", 2, "Every weekday 9:00")]   // no midnight crossed: the words stay
    [InlineData("30 22 * * 1-5", "UTC", 3, "Tue\u2013Sat 1:30")]   // 22:30 UTC is 1:30 the next morning: Tuesday to Saturday
    [InlineData("0 7 * * *", "UTC", -8, "Every day 23:00")]
    [InlineData("*/20 * * * *", "UTC", -8, "Every 20 min")]   // an interval has no clock time to move
    [InlineData("0 7 * * 1-5", "Mars/Base", -8, "Every weekday 7:00 Mars/Base")]   // a zone it cannot read: the words keep their own zone's name
    public async Task A_schedule_is_worded_in_the_local_zone_with_its_days_shifted(string cron, string zone, int localHours, string words)
    {
        _clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("local", TimeSpan.FromHours(localHours), "local", "local"));
        _ = await Create(1, "w", "schedule", cron, zone);

        var row = (await _service.Handle(new ListWorkflowsRequest(), Token)).Value.Workflows.Single();

        Assert.Equal(words, row.Trigger);
    }

    [Fact]
    public async Task A_workflow_that_never_ran_has_no_last_run_and_an_empty_strip()
    {
        _ = await Create(1, "w", "manual", cron: null);

        var row = (await _service.Handle(new ListWorkflowsRequest(), Token)).Value.Workflows.Single();

        Assert.Null(row.LastRun);
        Assert.Empty(row.Recent);
    }

    [Fact]
    public async Task The_last_run_is_the_newest_runs_status_and_start_time()
    {
        var id = await Create(1, "w", "manual", cron: null);
        _ = await Insert(id, "w", 1, WorkflowRunStatus.Succeeded, _now.AddMinutes(-30));
        _ = await Insert(id, "w", 2, WorkflowRunStatus.Failed, _now.AddMinutes(-3));

        var row = (await _service.Handle(new ListWorkflowsRequest(), Token)).Value.Workflows.Single();

        Assert.Equal(new WorkflowLastRun(WorkflowRunId.Of(WorkflowSlug.From("w"), 1, 2), "failed", _now.AddMinutes(-3)), row.LastRun);
    }

    [Theory]
    [InlineData("stopped", "stopped")]
    [InlineData("nothing", "nothing")]
    [InlineData("later", "other")]
    [InlineData("done", null)]
    public async Task The_last_run_says_when_it_did_not_do_the_work(string kind, string? told)
    {
        var id = WorkflowId.From("WF-00000000000000000000000000000001");
        var spec = new GraphSpec(Version: 1, Name: "Plan", Description: null, Concurrency: null, Resources: null,
            Nodes:
            [
                new GraphNode(NodeId.From("start"), "manual", Title: null, Config: [], OnFailure: null),
                new GraphNode(NodeId.From("ended"), "run_outcome", Title: null, Config: [], OnFailure: null),
            ],
            Edges: [new GraphEdge(NodeId.From("start"), Output: null, NodeId.From("ended"))]);
        _ = (await _workflows.Create(id, WorkflowSlug.From("w"), spec, "owner", Token)).Value;
        var run = await Insert(id, "w", 1, WorkflowRunStatus.Succeeded, _now.AddMinutes(-3));
        var output = new JsonObject { ["kind"] = kind, ["text"] = "Stopped at Review the plan.", ["by"] = "person" }.ToJsonString();
        _ = (await _runs.RecordNodeRun(new NodeRun(run.Id, NodeId.From("ended"), 0, NodeRunStatus.Succeeded, Input: null, output, Truncated: false, Error: null, Usage: null), Token)).Value;

        var row = (await _service.Handle(new ListWorkflowsRequest(), Token)).Value.Workflows.Single();

        Assert.Equal((told, told), (row.LastRun?.Outcome, row.Recent[0].Outcome));
    }

    [Fact]
    public async Task A_last_run_whose_revision_cannot_be_read_fails_the_list()
    {
        var id = await Create(1, "w", "manual", cron: null);
        _ = (await _workflows.Save(id, 1, Spec("w", "manual", cron: null), "owner", Token)).Value;
        _ = await Insert(id, "w", 1, WorkflowRunStatus.Succeeded, _now.AddMinutes(-3));
        var service = new ListWorkflowsService(new RevisionCountingWorkflowStore(_workflows) { Broken = 1 }, _runs, _clock);

        var listed = await service.Handle(new ListWorkflowsRequest(), Token);

        Assert.True(listed.IsError);
    }

    [Fact]
    public async Task A_last_run_whose_revision_no_longer_exists_is_listed_as_before()
    {
        var id = await Create(1, "w", "manual", cron: null);
        _ = (await _workflows.Save(id, 1, Spec("w", "manual", cron: null), "owner", Token)).Value;
        _ = await Insert(id, "w", 1, WorkflowRunStatus.Succeeded, _now.AddMinutes(-3));
        var service = new ListWorkflowsService(new RevisionCountingWorkflowStore(_workflows) { Gone = 1 }, _runs, _clock);

        var row = Assert.Single((await service.Handle(new ListWorkflowsRequest(), Token)).Value.Workflows);

        Assert.Equal("succeeded", row.LastRun?.Status);
        Assert.Null(row.LastRun?.Outcome);
    }

    [Fact]
    public async Task The_last_runs_revision_is_not_read_again_when_the_row_already_has_it()
    {
        var id = await Create(1, "w", "manual", cron: null);
        _ = await Insert(id, "w", 1, WorkflowRunStatus.Succeeded, _now.AddMinutes(-3));
        var store = new RevisionCountingWorkflowStore(_workflows);

        _ = (await new ListWorkflowsService(store, _runs, _clock).Handle(new ListWorkflowsRequest(), Token)).Value;

        Assert.Equal(1, store.RevisionReads);
    }

    [Fact]
    public async Task The_strip_holds_the_newest_ten_runs_newest_first()
    {
        var id = await Create(1, "w", "manual", cron: null);
        for (var n = 1; n <= 12; n++)
        {
            _ = await Insert(id, "w", n, n == 12 ? WorkflowRunStatus.Failed : WorkflowRunStatus.Succeeded, _now.AddMinutes(-60 + n));
        }

        var row = (await _service.Handle(new ListWorkflowsRequest(), Token)).Value.Workflows.Single();

        Assert.Equal(10, row.Recent.Count);
        Assert.Equal(("failed", WorkflowRunId.Of(WorkflowSlug.From("w"), 1, 12), 5.0), (row.Recent[0].Status, row.Recent[0].Run, row.Recent[0].Seconds));   // Insert ends each run 5 s after it started
        Assert.All(row.Recent.Skip(1), static r => Assert.Equal("succeeded", r.Status));
    }

    [Fact]
    public async Task An_active_schedule_says_its_next_run_and_a_by_hand_workflow_has_none()
    {
        var sum = await Create(1, "sum", "schedule", "*/20 * * * *");
        var daily = await Create(2, "weekday-check", "schedule", "0 7 * * 1-5");
        var hand = await Create(3, "by-hand", "manual", cron: null);
        foreach (var id in new[] { sum, daily, hand })
        {
            _ = (await _workflows.Activate(id, 1, Token)).Value;
        }

        var rows = (await _service.Handle(new ListWorkflowsRequest(), Token)).Value.Workflows.ToDictionary(static w => w.Slug.Value, StringComparer.Ordinal);

        Assert.Equal(new DateTimeOffset(2026, 11, 14, 11, 0, 0, TimeSpan.Zero), rows["sum"].NextRunAt);
        Assert.Equal(new DateTimeOffset(2026, 11, 16, 7, 0, 0, TimeSpan.Zero), rows["weekday-check"].NextRunAt);   // Sat -> Mon
        Assert.Null(rows["by-hand"].NextRunAt);
    }

    [Fact]
    public async Task A_schedule_with_a_timezone_that_is_not_a_string_lists_with_no_next_run_and_the_other_rows_are_unchanged()
    {
        var odd = await Create(1, "odd-zone", "schedule", "0 7 * * *", JsonValue.Create(5));
        var sum = await Create(2, "sum", "schedule", "*/20 * * * *");
        foreach (var id in new[] { odd, sum })
        {
            _ = (await _workflows.Activate(id, 1, Token)).Value;
        }

        var rows = (await _service.Handle(new ListWorkflowsRequest(), Token)).Value.Workflows.ToDictionary(static w => w.Slug.Value, StringComparer.Ordinal);

        Assert.Null(rows["odd-zone"].NextRunAt);
        Assert.Equal(new DateTimeOffset(2026, 11, 14, 11, 0, 0, TimeSpan.Zero), rows["sum"].NextRunAt);
    }

    [Fact]
    public async Task A_workflow_turned_off_after_it_was_on_is_paused_and_one_never_turned_on_is_not()
    {
        var nightly = await Create(1, "nightly", "schedule", "0 2 * * *");
        _ = await Create(2, "digest", "schedule", "0 8 * * *");   // never turned on: off, not paused
        var hand = await Create(3, "hand", "manual", cron: null);
        _ = (await _workflows.Activate(nightly, 1, Token)).Value;
        _ = (await _workflows.Pause(nightly, Token)).Value;
        _ = (await _workflows.Activate(hand, 1, Token)).Value;

        var rows = (await _service.Handle(new ListWorkflowsRequest(), Token)).Value.Workflows.ToDictionary(static w => w.Slug.Value, StringComparer.Ordinal);

        Assert.Equal((true, null), (rows["nightly"].Paused, rows["nightly"].NextRunAt));
        Assert.False(rows["digest"].Paused);
        Assert.False(rows["hand"].Paused);   // active
    }

    private static GraphSpec Spec(string name, string type, string? cron, JsonNode? timezone = null) =>
        new(Version: 1, name, Description: null, Concurrency: null, Resources: null,
            Nodes: [new GraphNode(NodeId.From("start"), type, Title: null, cron is null ? [] : new JsonObject { ["cron"] = cron, ["timezone"] = timezone ?? "UTC" })], Edges: []);

    // why: the run's stored status stays 'running' while its question is open, and Home counted it as work under way (#6180)
    [Fact]
    public async Task A_run_with_an_open_question_reads_as_waiting_in_the_list()
    {
        var id = await Create(1, "w", "manual", cron: null);
        var run = await Insert(id, "w", 1, WorkflowRunStatus.Running, _now.AddMinutes(-3));
        var node = NodeId.From("fix");
        _ = (await _runs.RecordNodeRun(new NodeRun(run.Id, node, 0, NodeRunStatus.Running, Input: null, Output: null, Truncated: false, Error: null, Usage: null), Token)).Value;
        var slice = new SliceHarness();
        var grant = await slice.HoldLease();
        var asked = new WorkflowQuestionPayload(run.Id, node, "Rerun?", [], Default: null, TimeoutAt: null, "service:workflow");
        _ = (await slice.Store.Append(slice.Events.Entry(EventTypes.WorkflowQuestion, asked, QuestionAsks.Key(EventTypes.WorkflowQuestion, run.Id, node)), grant, Token)).Value;
        var service = new ListWorkflowsService(_workflows, _runs, _clock, new QuestionAsks(new ViewsHarness().Views, slice.Store, slice.Events));

        var row = (await service.Handle(new ListWorkflowsRequest(), Token)).Value.Workflows.Single();

        Assert.Equal(("waiting", "waiting"), (row.LastRun!.Status, Assert.Single(row.Recent).Status));
    }

    private async Task<WorkflowId> Create(int number, string slug, string type, string? cron, JsonNode? timezone = null)
    {
        var id = WorkflowId.From("WF-" + number.ToString("D32", System.Globalization.CultureInfo.InvariantCulture));
        _ = (await _workflows.Create(id, WorkflowSlug.From(slug), Spec(slug, type, cron, timezone), "owner", Token)).Value;
        return id;
    }

    private async Task<WorkflowRun> Insert(WorkflowId id, string slug, int occurrence, WorkflowRunStatus status, DateTimeOffset startedAt)
    {
        var run = new WorkflowRun(WorkflowRunId.Of(WorkflowSlug.From(slug), 1, occurrence), id, 1, "{\"kind\":\"manual\"}", status, Outputs: null, Error: null, ItemId: null, startedAt, EndedAt: startedAt.AddSeconds(5));
        return (await _runs.Insert(run, Token)).Value;
    }
}
