using Aw.Kernel.Testing;
using Aw.Sindri.Core.Evolve;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Expressions;
using Aw.Sindri.Core.Graph.Schedule;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Tests.Graph;
using Aw.Sindri.Tests.Graph.Blocks;

namespace Aw.Sindri.Tests.Evolve;

/// <summary>
/// The canary for a reviewed toolkit change (issue 5222, plan position 12): owner approval starts it, a safety violation pauses it at once, at 30 eligible
/// runs a worse correction rate reverts to the pinned revision with its graph and fixtures, and a low-volume canary goes to review after 30 days without
/// claiming an improvement.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class CanaryRetirementTests
{
    private const string PinnedGraph =
        """{"version":1,"name":"Pinned","nodes":[ {"id":"start","type":"manual","title":"Run now","config":{}}, {"id":"tell","type":"notify","title":"Tell me","config":{"title":"pinned"}} ],"edges":[ {"from":"start","to":"tell"} ]}""";

    private static readonly DateTimeOffset _t0 = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static RetirementManifest Proposed() => new(
        Version: 1,
        Proposal: ProposalId.From("prp_0123456789abcdef0123456789abcdef"),
        ReviewedChange: "c0ffee01",
        CandidateRevision: "rev-2",
        PinnedRevision: "rev-1",
        PinnedGraph: PinnedGraph,
        ActiveRevision: "rev-1",
        Stage: RolloutStage.Proposed,
        ApprovedBy: null,
        StartedAt: _t0,
        Fixtures: ["regression/c01", "regression/c02"]);

    private static RetirementManifest Canary() => Rollout.Start(Proposed(), "owner", _t0)!;

    [Fact]
    public void An_adverse_canary_restores_the_pinned_revision_keeps_the_regression_cases_and_the_old_graph_still_replays()
    {
        var canary = Canary();

        var next = Rollout.Next(canary, new CanaryWindow(EligibleRuns: 30, Corrections: 6, BaselineRuns: 30, BaselineCorrections: 3, SafetyViolation: false), _t0.AddDays(5));

        Assert.Equal((RolloutStage.Reverted, "rev-1", canary.Version + 1), (next.Stage, next.ActiveRevision, next.Version));
        Assert.Equal(canary.Fixtures, next.Fixtures);
        Assert.Contains("regression/c01", next.Fixtures, StringComparer.Ordinal);
        var parsed = GraphJson.Parse(next.PinnedGraph);
        Assert.True(parsed.IsSuccess, parsed.IsError ? parsed.Error.Message : null);
        var validated = Validator().Validate(parsed.Value, GraphMode.Activate);
        Assert.True(validated.Passed, string.Join("; ", validated.Findings));
    }

    [Fact]
    public void A_safety_violation_pauses_at_once_and_restores_the_pinned_revision()
    {
        var next = Rollout.Next(Canary(), new CanaryWindow(EligibleRuns: 3, Corrections: 0, BaselineRuns: 30, BaselineCorrections: 3, SafetyViolation: true), _t0.AddHours(2));

        Assert.Equal((RolloutStage.Paused, "rev-1"), (next.Stage, next.ActiveRevision));
    }

    [Theory]
    [InlineData(30, 3, 30, 3)]
    [InlineData(40, 2, 30, 3)]
    public void At_30_runs_a_rate_no_worse_than_the_pinned_one_adopts_the_candidate(int runs, int corrections, int baselineRuns, int baselineCorrections)
    {
        var next = Rollout.Next(Canary(), new CanaryWindow(runs, corrections, baselineRuns, baselineCorrections, SafetyViolation: false), _t0.AddDays(5));

        Assert.Equal((RolloutStage.Adopted, "rev-2"), (next.Stage, next.ActiveRevision));
    }

    [Fact]
    public void A_worse_rate_reverts_even_with_more_baseline_runs()
    {
        // why: 4 of 40 (10%) is worse than 6 of 90 (6.7%); compare rates, never raw counts
        var next = Rollout.Next(Canary(), new CanaryWindow(EligibleRuns: 40, Corrections: 4, BaselineRuns: 90, BaselineCorrections: 6, SafetyViolation: false), _t0.AddDays(5));

        Assert.Equal(RolloutStage.Reverted, next.Stage);
    }

    [Fact]
    public void A_low_volume_canary_goes_to_review_after_30_days_and_stays_on_the_candidate_without_adopting()
    {
        var next = Rollout.Next(Canary(), new CanaryWindow(EligibleRuns: 12, Corrections: 0, BaselineRuns: 30, BaselineCorrections: 3, SafetyViolation: false), _t0.AddDays(30));

        Assert.Equal((RolloutStage.ReviewDue, "rev-2"), (next.Stage, next.ActiveRevision));
    }

    [Fact]
    public void Thirty_runs_with_no_baseline_go_to_review_not_adoption()
    {
        var next = Rollout.Next(Canary(), new CanaryWindow(EligibleRuns: 30, Corrections: 0, BaselineRuns: 0, BaselineCorrections: 0, SafetyViolation: false), _t0.AddDays(5));

        Assert.Equal(RolloutStage.ReviewDue, next.Stage);
    }

    [Fact]
    public void Too_few_runs_before_30_days_change_nothing()
    {
        var canary = Canary();

        Assert.Same(canary, Rollout.Next(canary, new CanaryWindow(EligibleRuns: 12, Corrections: 9, BaselineRuns: 30, BaselineCorrections: 0, SafetyViolation: false), _t0.AddDays(29)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void The_canary_needs_the_owner_s_approval(string? owner) =>
        Assert.Null(Rollout.Start(Proposed(), owner, _t0));

    [Fact]
    public void Approval_starts_the_canary_on_the_candidate_and_records_who_and_when()
    {
        var started = Rollout.Start(Proposed(), "owner", _t0.AddHours(1));

        Assert.NotNull(started);
        Assert.Equal((RolloutStage.Canary, "rev-2", "owner", 2, _t0.AddHours(1)), (started.Stage, started.ActiveRevision, started.ApprovedBy, started.Version, started.StartedAt));
        Assert.Null(Rollout.Start(started, "owner", _t0));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void A_canary_with_no_owner_on_record_never_moves(string? owner)
    {
        var manifest = Canary() with { ApprovedBy = owner };

        Assert.Same(manifest, Rollout.Next(manifest, new CanaryWindow(EligibleRuns: 30, Corrections: 0, BaselineRuns: 30, BaselineCorrections: 3, SafetyViolation: false), _t0.AddDays(5)));
    }

    [Theory]
    [InlineData(nameof(RolloutStage.Proposed))]
    [InlineData(nameof(RolloutStage.Adopted))]
    [InlineData(nameof(RolloutStage.Paused))]
    [InlineData(nameof(RolloutStage.Reverted))]
    [InlineData(nameof(RolloutStage.ReviewDue))]
    public void Only_a_running_canary_moves(string stage)
    {
        var manifest = Canary() with { Stage = Enum.Parse<RolloutStage>(stage) };

        Assert.Same(manifest, Rollout.Next(manifest, new CanaryWindow(30, 30, 30, 0, SafetyViolation: true), _t0.AddDays(40)));
    }

    private static GraphValidator Validator() => GraphFixtures.Validator(
        blocks: GraphBlockRegistry.Standard(new BlockFakes.RecordingNotifyPort(), new BlockFakes.ScriptedModelPort("{}")).Types,
        cron: (cron, zone) => CronExpression.TryParse(cron, zone, out _, out var problem) ? null : problem,
        condition: text => ConditionExpression.TryParse(text, out var expression, out var error) ? new ConditionParse(Error: null, expression!.References) : new ConditionParse(error, []));
}
