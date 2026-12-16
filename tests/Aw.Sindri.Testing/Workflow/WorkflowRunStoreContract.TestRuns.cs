using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Aw.Sindri.Testing.Workflow;

// Test runs (spec 2026-11-12 §3.2, P4a): a run carries 'mode' and 'test_options', and the readers that mean "real runs" skip test rows.
public abstract partial class WorkflowRunStoreContract
{
    private const string Options = "{\"withModel\":true,\"withAgents\":false,\"pins\":[]}";

    private static WorkflowRun TestRun(int occurrence, WorkflowRunStatus status = WorkflowRunStatus.Running) =>
        Run(occurrence, status) with { Mode = WorkflowRunMode.Test, TestOptions = Options };

    /// <summary>A test run reads back with its mode and its options.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_test_run_reads_back_with_its_mode_and_test_options()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        var run = TestRun(500);
        _ = (await store.Insert(run, Token)).Value;

        var read = (await store.Get(run.Id, Token)).Value;

        Expect.Equal(WorkflowRunMode.Test, read.Mode);
        Expect.Equal(Options, read.TestOptions);
    }

    /// <summary>A run that sets no mode is live and has no test options.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_live_run_reads_back_live_with_no_test_options()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        _ = (await store.Insert(Run(1), Token)).Value;

        var read = (await store.Get(Run(1).Id, Token)).Value;

        Expect.Equal(WorkflowRunMode.Live, read.Mode);
        Expect.Equal(expected: null, read.TestOptions);
    }

    /// <summary>A test run in flight takes no 'one-per-workflow' slot, so a live trigger still starts.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_test_run_in_flight_does_not_block_a_live_run_in_one_per_workflow()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        _ = (await store.Insert(TestRun(500), Token)).Value;

        var live = await store.Admit(Run(1), GraphConcurrency.OnePerWorkflow, Token);

        Expect.Equal(GraphStartKind.Started, live.Value);
    }

    /// <summary>A test run does not queue behind a live run and is not skipped by one.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_test_run_is_admitted_while_a_live_run_is_in_flight()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        _ = (await store.Insert(Run(1), Token)).Value;

        var test = await store.Admit(TestRun(500), GraphConcurrency.OnePerWorkflow, Token);

        Expect.Equal(GraphStartKind.Started, test.Value);
    }

    /// <summary>A live run in 'queue' mode starts at once when only a test run is in flight.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_live_run_in_queue_mode_does_not_queue_behind_a_test_run()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        _ = (await store.Insert(TestRun(500), Token)).Value;

        var live = await store.Admit(Run(1), GraphConcurrency.Queue, Token);

        Expect.Equal(GraphStartKind.Started, live.Value);
    }

    /// <summary>A test run still shows in the in-flight list, because purge must not delete resources under a running test.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task InFlight_still_lists_a_running_test_run()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        _ = (await store.Insert(TestRun(500), Token)).Value;

        var inFlight = (await store.InFlight(_workflow, Token)).Value;

        Expect.Sequence([TestRun(500).Id], inFlight.Select(static r => r.Id));
    }

    /// <summary>A test run's high occurrence does not move a schedule's floor.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task The_latest_occurrence_skips_test_runs()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        _ = (await store.Insert(Run(40) with { Trigger = "{\"kind\":\"schedule\"}" }, Token)).Value;
        _ = (await store.Insert(TestRun(500) with { Trigger = "{\"kind\":\"schedule\"}" }, Token)).Value;

        var latest = (await store.LatestOccurrence(_workflow, "schedule", Token)).Value;

        Expect.Equal(40, latest);
    }

    /// <summary>With only test runs of a trigger kind, there is no latest occurrence.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task The_latest_occurrence_is_null_when_only_test_runs_exist()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        _ = (await store.Insert(TestRun(500) with { Trigger = "{\"kind\":\"schedule\"}" }, Token)).Value;

        Expect.Equal(expected: null, (await store.LatestOccurrence(_workflow, "schedule", Token)).Value);
    }

    /// <summary>The recent list is live runs only, and test rows take no place in a page (the filter is in the query, not after it).</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Recent_lists_live_runs_only_and_test_rows_use_no_page_room()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        for (var n = 1; n <= 3; n++)
        {
            _ = (await store.Insert(Run(n, WorkflowRunStatus.Succeeded) with { StartedAt = KnownInstants.Epoch + TimeSpan.FromMinutes(n) }, Token)).Value;
        }

        for (var n = 500; n <= 502; n++)
        {
            _ = (await store.Insert(TestRun(n, WorkflowRunStatus.Succeeded) with { StartedAt = KnownInstants.Epoch + TimeSpan.FromMinutes(n) }, Token)).Value;
        }

        var page = (await store.Recent(_workflow, 0, 3, Token)).Value;

        Expect.Sequence([Run(3).Id, Run(2).Id, Run(1).Id], page.Select(static r => r.Id));
    }

    /// <summary>The count a delete reports holds every run of the workflow, live and test, in every status, and no other workflow's runs.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Count_holds_live_and_test_runs_of_the_workflow_only()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        _ = (await store.Insert(Run(1, WorkflowRunStatus.Succeeded), Token)).Value;
        _ = (await store.Insert(Run(2, WorkflowRunStatus.Failed), Token)).Value;
        _ = (await store.Insert(TestRun(500, WorkflowRunStatus.Succeeded), Token)).Value;
        _ = (await store.Insert(Run(3) with { WorkflowId = WorkflowId.From("WF-00000000000000000000000000000002"), Id = WorkflowRunId.Of(WorkflowSlug.From("another"), 1, 1) }, Token)).Value;

        Expect.Equal(3, (await store.Count(_workflow, Token)).Value);
        Expect.Equal(0, (await store.Count(WorkflowId.From("WF-00000000000000000000000000000009"), Token)).Value);
    }

    private static WorkflowRun TestRunOf(int revision, int occurrence, WorkflowRunStatus status = WorkflowRunStatus.Running) =>
        TestRun(occurrence, status) with { Id = WorkflowRunId.Of(_slug, revision, occurrence), Revision = revision };

    /// <summary>The first test of a revision is the first number of the test band, whatever live runs it has.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task The_first_test_occurrence_is_the_start_of_the_test_band_and_live_runs_do_not_move_it()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        _ = (await store.Insert(Run(1, WorkflowRunStatus.Succeeded), Token)).Value;
        _ = (await store.Insert(Run(999_999_999, WorkflowRunStatus.Succeeded), Token)).Value;

        Expect.Equal(WorkflowRunNumbers.TestFirst, (await store.NextTestOccurrence(_workflow, 1, Token)).Value);
    }

    /// <summary>Each test takes the number after the highest test of its revision; another revision's tests do not count.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task The_next_test_occurrence_follows_the_highest_test_of_the_same_revision_only()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        _ = (await store.Insert(TestRunOf(revision: 1, 1_000_000_000), Token)).Value;
        _ = (await store.Insert(TestRunOf(revision: 1, 1_000_000_001), Token)).Value;
        _ = (await store.Insert(TestRunOf(revision: 2, 1_000_000_007), Token)).Value;

        Expect.Equal(1_000_000_002, (await store.NextTestOccurrence(_workflow, 1, Token)).Value);
        Expect.Equal(1_000_000_008, (await store.NextTestOccurrence(_workflow, 2, Token)).Value);
        Expect.Equal(WorkflowRunNumbers.TestFirst, (await store.NextTestOccurrence(_workflow, 3, Token)).Value);
    }

    /// <summary>A revision with no ended test reads null, whatever live runs and other revisions' tests exist.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_revision_with_no_ended_test_has_no_latest_ended_test()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        _ = (await store.Insert(Run(1, WorkflowRunStatus.Succeeded), Token)).Value;
        _ = (await store.Insert(TestRunOf(revision: 1, 1_000_000_000, WorkflowRunStatus.Running), Token)).Value;
        _ = (await store.Insert(TestRunOf(revision: 2, 1_000_000_001, WorkflowRunStatus.Succeeded), Token)).Value;

        Expect.Equal(expected: null, (await store.LatestEndedTest(_workflow, 1, Token)).Value);
    }

    /// <summary>The newest ended test of the revision is the one by start time; a later failure replaces an earlier pass, a test still running is skipped, and live runs never count.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task The_latest_ended_test_is_the_newest_ended_test_of_that_revision()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        _ = (await store.Insert(TestRunOf(revision: 1, 1_000_000_000, WorkflowRunStatus.Succeeded) with { StartedAt = Minute(1) }, Token)).Value;
        _ = (await store.Insert(TestRunOf(revision: 1, 1_000_000_001, WorkflowRunStatus.Failed) with { StartedAt = Minute(2) }, Token)).Value;
        _ = (await store.Insert(TestRunOf(revision: 1, 1_000_000_002, WorkflowRunStatus.Running) with { StartedAt = Minute(3) }, Token)).Value;
        _ = (await store.Insert(TestRunOf(revision: 2, 1_000_000_003, WorkflowRunStatus.Succeeded) with { StartedAt = Minute(4) }, Token)).Value;
        _ = (await store.Insert(Run(5, WorkflowRunStatus.Succeeded) with { StartedAt = Minute(5) }, Token)).Value;

        var latest = (await store.LatestEndedTest(_workflow, 1, Token)).Value;

        Expect.Equal(TestRunOf(revision: 1, 1_000_000_001).Id, latest!.Id);
        Expect.Equal(WorkflowRunStatus.Failed, latest.Status);
    }
}
