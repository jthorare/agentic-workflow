using Aw.Kernel.Testing;
using Aw.Sindri.Core.DigestPlans;
using Aw.Sindri.Core.Digests;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Digests;

/// <summary>What goes in a digest and when there is none (issue 5255).</summary>
[Lane(TestLane.Unit)]
public sealed class DigestPlanTests
{
    private const string Sync = "service:index-sync";

    private static readonly DateTimeOffset _start = new(2026, 6, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Turning_it_on_delivers_nothing_and_the_first_digest_has_what_was_already_open()
    {
        var question = Question("q1");

        var opened = DigestPlan.Opened(Moment(day: 0), [question]);
        var first = DigestPlan.At(opened, Moment(day: 1), Runs(opened), [question]);

        Assert.Null(opened.Digest);
        Assert.Equal((_start, _start), (opened.Due, opened.Since));
        Assert.True(Assert.Single(Only(first).Decisions).New);
        Assert.Equal(_start, first.Since);
    }

    [Fact]
    public void A_quiet_day_is_a_mark_and_the_next_digest_covers_from_the_last_delivery()
    {
        var opened = DigestPlan.Opened(Moment(day: 0), []);

        var quiet = DigestPlan.At(opened, Moment(day: 1), Runs(opened), []);
        var busy = DigestPlan.At(quiet, Moment(day: 2), Runs(quiet), [Question("q1")]);

        Assert.Null(quiet.Digest);
        Assert.Equal(_start.AddDays(1), quiet.Due);
        Assert.NotNull(busy.Digest);
        Assert.Equal(_start, busy.Since);
    }

    [Fact]
    public void A_decision_that_only_kept_waiting_makes_no_digest_and_is_listed_in_the_next_one()
    {
        var old = Question("q1");
        var first = DigestPlan.At(DigestPlan.Opened(Moment(day: 0), []), Moment(day: 1), new DigestRuns([], []), [old]);

        var quiet = DigestPlan.At(first, Moment(day: 2), Runs(first), [old]);
        var next = DigestPlan.At(quiet, Moment(day: 3), Runs(quiet), [old, Question("q2")]);

        Assert.Null(quiet.Digest);
        Assert.Equal([("q2", true), ("q1", false)], Only(next).Decisions.Select(static d => (d.Key, d.New)));
    }

    [Fact]
    public void A_decision_that_is_asked_again_with_other_facts_is_new()
    {
        var first = DigestPlan.At(DigestPlan.Opened(Moment(day: 0), []), Moment(day: 1), new DigestRuns([], []), [Question("q1")]);

        var next = DigestPlan.At(first, Moment(day: 2), Runs(first), [Question("q1") with { Mark = "changed" }]);

        Assert.True(Assert.Single(Only(next).Decisions).New);
    }

    [Fact]
    public void A_failure_that_repeats_is_one_line_with_its_count_each_day_until_it_stops()
    {
        var failure = Failure("failure:service:index-sync", Sync);
        var opened = DigestPlan.Opened(Moment(day: 0), []);
        var first = DigestPlan.At(opened, Moment(day: 1), Runs(opened, Outcome(ok: false), Outcome(ok: false), Outcome(ok: false)), [failure]);

        var second = DigestPlan.At(first, Moment(day: 2), Runs(first, Outcome(ok: false)), [failure]);

        Assert.Equal((true, 3), (Assert.Single(Only(first).Failures).New, Only(first).Failures[0].Failures));
        Assert.Equal((false, 1), (Assert.Single(Only(second).Failures).New, Only(second).Failures[0].Failures));
    }

    [Fact]
    public void Failed_scheduled_runs_of_one_workflow_are_one_line_that_opens_the_newest()
    {
        var opened = DigestPlan.Opened(Moment(day: 0), []);
        DigestOpen[] open =
        [
            Failure("sindri:run-failed:nightly@3:1", "workflow:nightly") with { Route = "workflow-run/nightly@3:1" },
            Failure("sindri:run-failed:nightly@3:2", "workflow:nightly") with { Route = "workflow-run/nightly@3:2", Since = _start.AddHours(5) },
        ];

        var plan = DigestPlan.At(opened, Moment(day: 1), Runs(opened), open);

        Assert.Equal("workflow-run/nightly@3:2", Assert.Single(Only(plan).Failures).Route);
        Assert.Equal(2, plan.Known.Count);
    }

    [Fact]
    public void Turning_it_on_tracks_only_what_can_recover()
    {
        DigestOpen[] open = [Failure("a", "workflow:nightly"), Failure("b", Sync), Failure("sindri:run-failed:board-pipeline@1:1", "sindri:run-failed:board-pipeline@1:1"), Failure("c", "connection:linear:work")];

        Assert.Equal([Sync, "workflow:nightly"], DigestPlan.Opened(Moment(day: 0), open).Failing);
    }

    [Fact]
    public void A_recovery_is_a_digest_of_its_own_and_takes_the_failure_off()
    {
        var failure = Failure("sindri:run-failed:nightly@3:1", "workflow:nightly");
        var failed = DigestPlan.Opened(Moment(day: 0), [failure]);
        var ok = new DigestOutcome("workflow:nightly", Ok: true, "workflow-run/nightly@3:2", _start.AddHours(3));

        var back = DigestPlan.At(failed, Moment(day: 1), Runs(failed, ok), [failure]);
        var after = DigestPlan.At(back, Moment(day: 2), Runs(back), [failure]);

        var recovery = Assert.Single(Only(back).Recoveries);
        Assert.Equal(("Workflow nightly works again", "workflow-run/nightly@3:2", _start.AddHours(3)), (recovery.Title, recovery.Route, recovery.Since));
        Assert.Empty(Only(back).Failures);
        Assert.Null(after.Digest);   // the owner never opened the old failed run; it stays on Home and is not a failure again
    }

    [Fact]
    public void A_failure_whose_home_row_arrived_after_opening_still_recovers_on_a_later_success()
    {
        var failure = Failure("sindri:run-failed:nightly@3:1", "workflow:nightly");
        var opened = DigestPlan.Opened(Moment(day: 0), []);   // failure event predated opening, but Home row had not landed yet
        var first = DigestPlan.At(opened, Moment(day: 1), Runs(opened), [failure]);
        var ok = new DigestOutcome("workflow:nightly", Ok: true, "workflow-run/nightly@3:2", _start.AddDays(1).AddHours(3));

        var back = DigestPlan.At(first, Moment(day: 2), Runs(first, ok), [failure]);

        Assert.Contains("workflow:nightly", first.Failing, StringComparer.Ordinal);
        Assert.Equal("workflow:nightly", Assert.Single(Only(back).Recoveries).Key);
        Assert.Empty(Only(back).Failures);
    }

    [Fact]
    public void Lines_are_grouped_by_project_with_the_unnamed_ones_last()
    {
        var opened = DigestPlan.Opened(Moment(day: 0), []);
        DigestOpen[] open = [Question("q1"), Question("q2") with { Project = "web" }, Question("q3") with { Project = "api" }];

        var plan = DigestPlan.At(opened, Moment(day: 1), Runs(opened), open);

        Assert.Equal(["api", "web", null], plan.Digest!.Groups.Select(static g => g.Project), StringComparer.Ordinal);
    }

    [Fact]
    public void Lines_past_the_limit_are_counted_and_failures_are_kept_first()
    {
        var opened = DigestPlan.Opened(Moment(day: 0), []);
        DigestOpen[] open = [.. Enumerable.Range(0, DailyDigest.MaxEntries + 5).Select(static n => Question("q" + n.ToString(System.Globalization.CultureInfo.InvariantCulture))), Failure("failure:service:index-sync", Sync)];

        var plan = DigestPlan.At(opened, Moment(day: 1), Runs(opened), open);

        Assert.Equal(6, plan.Digest!.Omitted);
        _ = Assert.Single(Only(plan).Failures);
        Assert.Equal(open.Length, plan.Known.Count);
    }

    private static DigestMoment Moment(int day) => new(_start.AddDays(day), _start.AddDays(day), Cursor: day * 100, "UTC");

    private static DigestRuns Runs(DigestRecord last, params DigestOutcome[] outcomes)
    {
        var runs = new DigestRuns(last.Failing, last.Recovered);
        Array.ForEach(outcomes, runs.Add);
        return runs;
    }

    private static DigestOutcome Outcome(bool ok) => DigestOutcome.OfService(ServiceName.From("index-sync"), ok, _start);

    private static DigestOpen Question(string id) => new(id, "mark-" + id, FailureOf: null, "Which one?", Repo: null, Project: null, _start, "needs-you/" + id);

    private static DigestOpen Failure(string id, string of) => new(id, "mark-" + id, of, "It failed", Repo: null, Project: null, _start, "service/index-sync");

    private static DigestGroup Only(DigestRecord record) => Assert.Single(record.Digest!.Groups);
}
