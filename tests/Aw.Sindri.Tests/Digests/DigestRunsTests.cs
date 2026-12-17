using Aw.Kernel.Testing;
using Aw.Sindri.Core.DigestPlans;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Digests;

/// <summary>What failed and what recovered in a digest's window (issue 5255).</summary>
[Lane(TestLane.Unit)]
public sealed class DigestRunsTests
{
    private const string Scheduled = """{"kind":"schedule","date":"2026-06-02"}""";

    private static readonly DateTimeOffset _at = new(2026, 6, 2, 3, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_day_of_successes_leaves_nothing()
    {
        var runs = new DigestRuns([], []);

        runs.Add(Sync(ok: true));
        runs.Add(Nightly(occurrence: 1, ok: true));

        Assert.Empty(runs.Failing);
        Assert.Empty(runs.Recovered);
        Assert.Empty(runs.Back);
    }

    [Fact]
    public void Scheduled_runs_of_one_workflow_count_together_whatever_their_revision()
    {
        var runs = new DigestRuns([], []);

        runs.Add(Nightly(occurrence: 1, ok: false));
        runs.Add(Nightly(occurrence: 2, ok: false));
        runs.Add(DigestOutcome.OfRun(WorkflowRunId.From("nightly@4:1"), Scheduled, ok: false, _at)!);

        Assert.Equal(3, runs.FailuresOf("workflow:nightly"));
        Assert.Equal("workflow:nightly", Assert.Single(runs.Failing));
        Assert.Equal(0, runs.FailuresOf("service:index-sync"));
        Assert.Equal(0, runs.FailuresOf(key: null));
    }

    [Fact]
    public void A_success_after_an_earlier_windows_failure_is_a_recovery()
    {
        var runs = new DigestRuns(["service:index-sync"], []);

        runs.Add(Sync(ok: true, hours: 1));
        runs.Add(Sync(ok: true, hours: 2));

        Assert.Empty(runs.Failing);
        Assert.Equal("service:index-sync", Assert.Single(runs.Recovered));
        Assert.Equal((_at.AddHours(1), "service/index-sync"), (Assert.Single(runs.Back).At, runs.Back[0].Route));
    }

    [Fact]
    public void A_failure_after_a_recovery_is_failing_and_no_recovery()
    {
        var runs = new DigestRuns(["service:index-sync"], []);

        runs.Add(Sync(ok: true));
        runs.Add(Sync(ok: false));

        Assert.Equal("service:index-sync", Assert.Single(runs.Failing));
        Assert.Empty(runs.Recovered);
        Assert.Empty(runs.Back);
    }

    [Theory]
    [InlineData("""{"kind":"manual","by":"human:ui"}""")]
    [InlineData("""{"kind":"workflow_call"}""")]
    [InlineData("""{"kind":"rerun","original":{"kind":"schedule"}}""")]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData(null)]
    public void A_run_no_schedule_started_never_counts_for_or_against_another_run(string? trigger)
    {
        Assert.Null(DigestOutcome.OfRun(WorkflowRunId.From("board-pipeline@1:1"), trigger, ok: false, _at));
        Assert.Null(DigestOutcome.OfRun(WorkflowRunId.From("board-pipeline@1:2"), trigger, ok: true, _at));
    }

    private static DigestOutcome Sync(bool ok, int hours = 0) => DigestOutcome.OfService(ServiceName.From("index-sync"), ok, _at.AddHours(hours));

    private static DigestOutcome Nightly(int occurrence, bool ok) => DigestOutcome.OfRun(WorkflowRunId.Of(WorkflowSlug.From("nightly"), 3, occurrence), Scheduled, ok, _at)!;
}
