using System.Globalization;
using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Outcomes;
using Aw.Sindri.Host;

namespace Aw.Sindri.Tests.Outcomes;

/// <summary>
/// The outcome cohort contract on synthetic data (issue 5262, PR 1). Each test names the plan row it covers: RetriesCountOnce, LostOutcomes,
/// EmptyCohort, ReplayAtCutoff, ContractReplay, IntakeMembership.
/// </summary>
public sealed class OutcomeCohortContractTests
{
    private const string Prs = "pr-correction-rate";
    private const string Intakes = "intake-completion";
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(SindriJsonContext.Default);
    private static readonly DateTimeOffset _from = new(2026, 11, 2, 0, 0, 0, TimeSpan.Zero);

    // The window is one week; the horizon is one week; the default cutoff time is 30 days in, past every unit's horizon.
    private static OutcomeBounds Bounds(long cutoff = 1000, int cutoffDay = 30) => new(_from, _from.AddDays(7), cutoff, _from.AddDays(cutoffDay));

    private static OutcomeMetric Metric(OutcomeEvidence numerator = OutcomeEvidence.Failure, int minimumSample = 1) =>
        new(Prs, 1, "pilot-prs", "pilot-pr", 3, "github:pr", "enrolledAt", TimeSpan.FromDays(7), ["test"], numerator, minimumSample);

    private static OutcomeMetric IntakeMetric() => Metric(OutcomeEvidence.Success) with { Name = Intakes, Cohort = "pilot-intakes", Unit = "sindri:intake" };

    private static RecordKey Pr(int number) => RecordKey.From("github:pr/1296269-" + number.ToString(CultureInfo.InvariantCulture));

    private static OutcomeObservation Seen(RecordKey unit, OutcomeEvidence evidence, long sequence, int day = 1) =>
        new(Prs, 1, unit, evidence, sequence, _from.AddDays(day));

    private static OutcomeObservation Try(RecordKey unit, int attempt, long sequence, string? session = null) =>
        Seen(unit, OutcomeEvidence.Attempt, sequence) with { Attempt = attempt, Session = session is null ? null : SessionId.From(session) };

    private static OutcomeResult Counted(OutcomeMetric metric, OutcomeBounds bounds, IReadOnlyList<OutcomeObservation> observations, params OutcomeMissing[] missing)
    {
        var result = OutcomeCohort.Count(metric, bounds, observations, missing);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        return result.Value;
    }

    // The plan's worked example: 20 eligible pull requests, 16 with an adjudicated review, 2 of those corrected.
    private static List<OutcomeObservation> TwentyPullRequests()
    {
        var seen = new List<OutcomeObservation>();
        for (var n = 1; n <= 20; n++)
        {
            seen.Add(Seen(Pr(n), OutcomeEvidence.Enrolled, n));
            if (n <= 16)
            {
                seen.Add(Seen(Pr(n), n <= 14 ? OutcomeEvidence.Success : OutcomeEvidence.Failure, 100 + n));
            }
        }

        return seen;
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void Three_retries_and_a_repeated_outcome_count_one_unit()   // RetriesCountOnce
    {
        var pr = Pr(1);
        List<OutcomeObservation> seen =
        [
            Seen(pr, OutcomeEvidence.Enrolled, 1), Seen(pr, OutcomeEvidence.Enrolled, 2),
            Try(pr, 1, 3), Try(pr, 2, 4), Try(pr, 2, 5), Try(pr, 3, 6), Try(pr, 4, 7),
            Seen(pr, OutcomeEvidence.Success, 8), Seen(pr, OutcomeEvidence.Success, 9),
        ];

        var result = Counted(Metric(OutcomeEvidence.Success), Bounds(), seen);

        Assert.Equal(new OutcomeCounts(Eligible: 1, Success: 1, Failure: 0, Unknown: 0, Pending: 0, Excluded: 0, Attempts: 4, Sessions: 0), result.Counts);
        Assert.Equal(new OutcomeRate(1, 1), result.Rate);
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void A_later_outcome_of_a_retried_unit_replaces_the_earlier_one()   // RetriesCountOnce
    {
        List<OutcomeObservation> seen = [Seen(Pr(1), OutcomeEvidence.Enrolled, 1), Seen(Pr(1), OutcomeEvidence.Success, 9), Seen(Pr(1), OutcomeEvidence.Failure, 4)];

        var result = Counted(Metric(), Bounds(), seen);

        Assert.Equal((1, 1, 0), (result.Counts.Eligible, result.Counts.Success, result.Counts.Failure));
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void Units_without_an_outcome_stay_in_the_eligible_count()   // LostOutcomes
    {
        // Counted 9 days in: a unit enrolled on day 0 is past its 7-day horizon, one enrolled on day 5 is still inside it.
        List<OutcomeObservation> seen =
        [
            Seen(Pr(1), OutcomeEvidence.Enrolled, 1, day: 0), Seen(Pr(1), OutcomeEvidence.Success, 2),
            Seen(Pr(2), OutcomeEvidence.Enrolled, 3, day: 0),
            Seen(Pr(3), OutcomeEvidence.Enrolled, 4, day: 0), Try(Pr(3), 1, 5),   // started, never ended
            Seen(Pr(4), OutcomeEvidence.Enrolled, 6, day: 5),
        ];

        var result = Counted(Metric(OutcomeEvidence.Success), Bounds(cutoffDay: 9), seen);

        Assert.Equal(new OutcomeCounts(Eligible: 4, Success: 1, Failure: 0, Unknown: 2, Pending: 1, Excluded: 0, Attempts: 1, Sessions: 0), result.Counts);
        Assert.Equal(new OutcomeRate(1, 4), result.Coverage);
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void A_unit_is_pending_until_its_horizon_ends_and_unknown_from_then_on()   // LostOutcomes
    {
        // Counted exactly 7 days after the first unit enrolled, with a 7-day horizon.
        List<OutcomeObservation> seen = [Seen(Pr(1), OutcomeEvidence.Enrolled, 1, day: 0), Seen(Pr(2), OutcomeEvidence.Enrolled, 2, day: 1)];

        var result = Counted(Metric(), Bounds(cutoffDay: 7), seen);

        Assert.Equal((2, 1, 1), (result.Counts.Eligible, result.Counts.Unknown, result.Counts.Pending));
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void An_outcome_confirmed_after_the_horizon_still_counts()   // LostOutcomes
    {
        var result = Counted(Metric(), Bounds(), [Seen(Pr(1), OutcomeEvidence.Enrolled, 1, day: 0), Seen(Pr(1), OutcomeEvidence.Failure, 2, day: 20)]);

        Assert.Equal((1, 1, 0), (result.Counts.Eligible, result.Counts.Failure, result.Counts.Unknown));
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void An_empty_cohort_has_a_zero_denominator_and_no_rate()   // EmptyCohort
    {
        var result = Counted(Metric(), Bounds(), []);

        Assert.Equal(new OutcomeCounts(0, 0, 0, 0, 0, 0, 0, 0), result.Counts);
        Assert.Null(result.Rate);
        Assert.Null(result.Coverage);
        Assert.True(result.Complete);
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void Eligible_units_with_no_confirmed_outcome_give_no_rate_and_zero_coverage()   // EmptyCohort
    {
        var result = Counted(Metric(), Bounds(), [Seen(Pr(1), OutcomeEvidence.Enrolled, 1), Seen(Pr(2), OutcomeEvidence.Enrolled, 2)]);

        Assert.Null(result.Rate);
        Assert.Equal(new OutcomeRate(0, 2), result.Coverage);
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void Twenty_eligible_sixteen_reviewed_two_corrected_is_2_of_16_and_16_of_20()   // the plan's worked example
    {
        var result = Counted(Metric(minimumSample: 10), Bounds(), TwentyPullRequests());

        Assert.Equal(new OutcomeRate(2, 16), result.Rate);
        Assert.Equal(new OutcomeRate(16, 20), result.Coverage);
        Assert.Equal((20, 4), (result.Counts.Eligible, result.Counts.Unknown));
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void Fewer_confirmed_units_than_the_minimum_sample_give_counts_and_no_rate()
    {
        var result = Counted(Metric(minimumSample: 17), Bounds(), TwentyPullRequests());

        Assert.Null(result.Rate);
        Assert.Equal(new OutcomeRate(16, 20), result.Coverage);
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void The_same_cutoff_gives_the_same_result_after_late_evidence()   // ReplayAtCutoff
    {
        List<OutcomeObservation> seen = [Seen(Pr(1), OutcomeEvidence.Enrolled, 1), Seen(Pr(1), OutcomeEvidence.Success, 2), Seen(Pr(2), OutcomeEvidence.Enrolled, 3)];
        var first = Counted(Metric(), Bounds(cutoff: 10), seen);
        List<OutcomeObservation> later = [.. seen, Seen(Pr(2), OutcomeEvidence.Failure, 11), Seen(Pr(3), OutcomeEvidence.Enrolled, 12)];

        var replay = Counted(Metric(), Bounds(cutoff: 10), later);
        var next = Counted(Metric(), Bounds(cutoff: 12), later);

        Assert.Equal(AwJson.Serialize(first, _json), AwJson.Serialize(replay, _json));
        Assert.Equal(first.Key, replay.Key);
        Assert.NotEqual(first.Key, next.Key, StringComparer.Ordinal);
        Assert.Equal((3, 1, new OutcomeRate(1, 2)), (next.Counts.Eligible, next.Counts.Failure, next.Rate));
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void A_missing_page_gives_an_incomplete_result_with_no_rate()
    {
        var result = Counted(Metric(minimumSample: 10), Bounds(), TwentyPullRequests(), OutcomeMissing.LedgerPage, OutcomeMissing.LedgerPage);

        Assert.False(result.Complete);
        Assert.Equal(OutcomeMissing.LedgerPage, Assert.Single(result.Missing));
        Assert.Null(result.Rate);
        Assert.Null(result.Coverage);
        Assert.Equal(20, result.Counts.Eligible);
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void A_result_round_trips_and_two_reads_are_one_result()   // ContractReplay
    {
        var bytes = AwJson.Serialize(Counted(Metric(minimumSample: 10), Bounds(), TwentyPullRequests()), _json);
        Golden.Match(Encoding.UTF8.GetString(bytes) + "\n", typeof(OutcomeCohortContractTests).Assembly, "Golden/Outcomes/OutcomeCohort.v1.json", Normalization.None);

        var once = OutcomeCohort.Read(bytes, _json);
        var twice = OutcomeCohort.Read(bytes, _json);

        Assert.True(once.IsSuccess && twice.IsSuccess, once.IsError ? once.Error.Message : null);
        Assert.Equal(AwJson.Serialize(once.Value, _json), AwJson.Serialize(twice.Value, _json));
        Assert.Equal(bytes, AwJson.Serialize(once.Value, _json));
        Assert.Equal(once.Value.Key, twice.Value.Key);
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void A_result_of_another_contract_version_is_refused()   // ContractReplay
    {
        var json = Encoding.UTF8.GetString(AwJson.Serialize(Counted(Metric(), Bounds(), TwentyPullRequests()), _json));
        Assert.Contains("\"contract\":1,", json, StringComparison.Ordinal);

        var read = OutcomeCohort.Read(Encoding.UTF8.GetBytes(json.Replace("\"contract\":1,", "\"contract\":2,", StringComparison.Ordinal)), _json);

        Assert.True(read.IsError);
        Assert.Equal("SND-OBS-004", read.Error.Code);
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void A_later_contract_with_another_shape_is_refused_by_its_version()   // ContractReplay
    {
        var later = OutcomeCohort.Read("""{"contract":2,"units":[]}"""u8, _json);
        var unversioned = OutcomeCohort.Read("""{"units":[]}"""u8, _json);
        var broken = OutcomeCohort.Read("""{"contract":"""u8, _json);

        Assert.Equal("SND-OBS-004", later.IsError ? later.Error.Code : "read");
        Assert.Equal("AW-KERNEL-001", unversioned.IsError ? unversioned.Error.Code : "read");
        Assert.Equal("AW-KERNEL-001", broken.IsError ? broken.Error.Code : "read");
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void A_definition_and_an_observation_round_trip()   // ContractReplay
    {
        var metric = AwJson.Deserialize<OutcomeMetric>(AwJson.Serialize(Metric(), _json), _json);
        var seen = Try(Pr(7), 2, 41, session: "0192f0c1-a2b3") with { Labels = ["test"] };
        var back = AwJson.Deserialize<OutcomeObservation>(AwJson.Serialize(seen, _json), _json);

        Assert.True(metric.IsSuccess && back.IsSuccess);
        Assert.Equal((Prs, TimeSpan.FromDays(7), OutcomeEvidence.Failure, "test"), (metric.Value.Name, metric.Value.Horizon, metric.Value.Numerator, Assert.Single(metric.Value.Exclusions)));
        Assert.Equal(seen with { Labels = null }, back.Value with { Labels = null });
        Assert.Equal("test", Assert.Single(back.Value.Labels ?? []));
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void An_abandoned_intake_and_two_sibling_pull_requests_are_two_intakes_two_pull_requests_and_one_completed_intake()   // IntakeMembership
    {
        var abandoned = RecordKey.From("sindri:intake/a");
        var shipped = RecordKey.From("sindri:intake/b");
        List<OutcomeObservation> seen =
        [
            Seen(abandoned, OutcomeEvidence.Enrolled, 1) with { Metric = Intakes },
            Seen(shipped, OutcomeEvidence.Enrolled, 2) with { Metric = Intakes }, Seen(shipped, OutcomeEvidence.Success, 9) with { Metric = Intakes },
            Seen(Pr(1), OutcomeEvidence.Enrolled, 3), Try(Pr(1), 1, 4, session: "shared-session"),
            Seen(Pr(2), OutcomeEvidence.Enrolled, 5), Try(Pr(2), 1, 6, session: "shared-session"),
        ];

        var intakes = Counted(IntakeMetric(), Bounds(), seen);
        var pullRequests = Counted(Metric(), Bounds(), seen);

        Assert.Equal((2, 1, 1), (intakes.Counts.Eligible, intakes.Counts.Success, intakes.Counts.Unknown));
        Assert.Equal((2, 2, 1), (pullRequests.Counts.Eligible, pullRequests.Counts.Attempts, pullRequests.Counts.Sessions));
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void A_test_run_is_excluded_and_evidence_without_an_enrollment_adds_no_unit()
    {
        List<OutcomeObservation> seen =
        [
            Seen(Pr(1), OutcomeEvidence.Enrolled, 1) with { Labels = ["test"] }, Seen(Pr(1), OutcomeEvidence.Success, 2),
            Seen(Pr(2), OutcomeEvidence.Success, 3), Try(Pr(2), 1, 4),
        ];

        var result = Counted(Metric(), Bounds(), seen);

        Assert.Equal(new OutcomeCounts(Eligible: 0, Success: 0, Failure: 0, Unknown: 0, Pending: 0, Excluded: 1, Attempts: 0, Sessions: 0), result.Counts);
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void The_window_includes_its_start_and_excludes_its_end()
    {
        List<OutcomeObservation> seen = [Seen(Pr(1), OutcomeEvidence.Enrolled, 1, day: 0), Seen(Pr(2), OutcomeEvidence.Enrolled, 2, day: 7), Seen(Pr(3), OutcomeEvidence.Enrolled, 3, day: -1)];

        var result = Counted(Metric(), Bounds(), seen);

        Assert.Equal(1, result.Counts.Eligible);
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void A_repeated_enrollment_does_not_move_a_unit_into_a_later_window()
    {
        List<OutcomeObservation> seen = [Seen(Pr(1), OutcomeEvidence.Enrolled, 5, day: 3), Seen(Pr(1), OutcomeEvidence.Enrolled, 1, day: -3)];

        var result = Counted(Metric(), Bounds(), seen);

        Assert.Equal(0, result.Counts.Eligible);
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void Observations_of_another_definition_version_are_not_counted()
    {
        var result = Counted(Metric(), Bounds(), [Seen(Pr(1), OutcomeEvidence.Enrolled, 1), Seen(Pr(2), OutcomeEvidence.Enrolled, 2) with { MetricVersion = 2 }]);

        Assert.Equal(1, result.Counts.Eligible);
    }

    [Fact, Trait("Lane", "unit"), Trait("Outcome", "observability")]
    public void A_definition_or_bounds_that_cannot_be_counted_are_refused()
    {
        var local = new DateTimeOffset(2026, 11, 2, 0, 0, 0, TimeSpan.FromHours(2));
        Result<OutcomeResult>[] refused =
        [
            OutcomeCohort.Count(Metric(OutcomeEvidence.Attempt), Bounds(), [], []),
            OutcomeCohort.Count(Metric() with { Version = 0 }, Bounds(), [], []),
            OutcomeCohort.Count(Metric() with { Horizon = TimeSpan.Zero }, Bounds(), [], []),
            OutcomeCohort.Count(Metric(minimumSample: -1), Bounds(), [], []),
            OutcomeCohort.Count(Metric(), Bounds() with { To = _from }, [], []),
            OutcomeCohort.Count(Metric(), Bounds() with { From = local }, [], []),
            OutcomeCohort.Count(Metric(), Bounds() with { CutoffAt = local }, [], []),
            OutcomeCohort.Count(Metric(), Bounds(cutoff: -1), [], []),
        ];

        Assert.All(refused, static r => Assert.Equal("SND-OBS-005", r.IsError ? r.Error.Code : "counted"));
    }
}
