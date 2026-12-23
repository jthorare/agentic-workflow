using Aw.BugFix.Core.Errors;
using Aw.BugFix.Core.Ids;
using Aw.BugFix.Core.Model;
using Aw.BugFix.Core.Rules;
using Aw.BugFix.Features.AdvanceReport;
using Aw.BugFix.Features.JudgeCandidate;
using Aw.BugFix.Features.Resume;
using Aw.BugFix.Testing;
using Aw.Kernel;

namespace Aw.BugFix.Tests.Slices;

/// <summary>A candidate whose check passes and that judge calls partial is its own outcome, so the skill opens a draft PR for it (issue 5960).</summary>
public sealed class PartialReportTests : IDisposable
{
    private const string SweepFile = "/state/sweep.md";
    private const string AfterDeploy = "Only provable after deploy: the queue drains in production";

    private readonly World _w = new();

    public void Dispose() => _w.Dispose();

    [Fact, Trait("Lane", "unit")]
    public async Task A_partial_candidate_whose_check_passes_is_reported_as_partial()
    {
        var c1 = await Judged(JudgeDecision.Partial, "the empty list is not covered");

        var result = World.Ok(await Report(c1));
        var next = World.Ok(await _w.Run<ResumeRequest, ResumeResponse>(new ResumeRequest(World.State))).Next;

        Assert.Equal((Phase.Report, BugFixStatus.Partial), (result.Phase, result.Status));
        Assert.Equal(BugFixStatus.Partial, _w.Now.Status);
        Assert.StartsWith("done (partial)", next, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Unresolved_is_refused_while_the_last_candidate_is_a_partial_fix()
    {
        _ = await Judged(JudgeDecision.Partial, "the empty list is not covered");

        var error = World.Refused(await _w.Run<AdvanceReportRequest, AdvanceReportResponse>(new AdvanceReportRequest(World.State, Candidate: null, Unresolved: true)), BugFixErrors.ReportRefused);

        Assert.Contains("--candidate c1", error.Message, StringComparison.Ordinal);
        Assert.Equal(BugFixStatus.Active, _w.Now.Status);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_candidate_judge_calls_unresolved_is_not_reported_as_partial()
    {
        var c1 = await Judged(JudgeDecision.Unresolved, "the diff does not touch the report");

        _ = World.Refused(await Report(c1), BugFixErrors.ReportRefused);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task At_the_cap_the_next_step_reports_the_partial_candidate()
    {
        _ = await Judged(JudgeDecision.Partial, "the empty list is not covered");
        var state = _w.Now;
        var capped = state with { Attempt = BugFixState.MaxAttempts, Candidates = [state.Candidates[0] with { Attempt = BugFixState.MaxAttempts }] };

        Assert.Equal("advance report --candidate c1 --sweep <sweep.md>", NextStep.For(capped));
        Assert.Contains("advance report --candidate c1", World.Refused(AttemptRule.CanStart(capped, FixMode.A), BugFixErrors.AttemptRefused).Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_partial_fix_of_an_earlier_attempt_is_not_reported()
    {
        var c1 = await Judged(JudgeDecision.Partial, "the empty list is not covered");
        using (_w.Store.Lock(World.State, create: false).Value)
        {
            _w.Store.Save(World.State, _w.Now with { Attempt = 2 });
        }

        var error = World.Refused(await Report(c1), BugFixErrors.ReportRefused);
        var unresolved = World.Ok(await _w.Run<AdvanceReportRequest, AdvanceReportResponse>(new AdvanceReportRequest(World.State, Candidate: null, Unresolved: true)));

        Assert.Contains("c1 is from attempt 1", error.Message, StringComparison.Ordinal);
        Assert.Equal(BugFixStatus.Unresolved, unresolved.Status);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_partial_report_records_the_candidate_the_run_settled_on()
    {
        var c1 = await Judged(JudgeDecision.Partial, "the empty list is not covered");

        _ = World.Ok(await Report(c1));

        Assert.Equal(c1, _w.Now.ResolvedBy);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Proof_that_needs_a_deploy_waits_for_the_other_candidate_of_its_attempt()
    {
        _ = await Judged(JudgeDecision.Partial, AfterDeploy);
        var state = _w.Now;
        var c1 = state.Candidates[0];
        var unrun = state with { Mode = FixMode.B, Candidates = [c1, c1 with { Id = CandidateId.Numbered(2), Run = null, Verdict = null }] };
        var failed = unrun with { Candidates = [c1, unrun.Candidates[1] with { Run = c1.Run! with { Passed = false } }] };

        Assert.Contains("record-run c2", NextStep.For(unrun), StringComparison.Ordinal);
        Assert.Contains("c2 has not been evaluated", World.Refused(AttemptRule.CanStart(unrun, FixMode.A), BugFixErrors.AttemptRefused).Message, StringComparison.Ordinal);
        Assert.Equal("advance report --candidate c1 --sweep <sweep.md>", NextStep.For(failed));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Proof_that_needs_a_deploy_ends_the_attempts()
    {
        _ = await Judged(JudgeDecision.Partial, AfterDeploy);

        var refused = World.Refused(await _w.Start(), BugFixErrors.AttemptRefused);

        Assert.Contains("advance report --candidate c1", refused.Message, StringComparison.Ordinal);
        Assert.Equal("advance report --candidate c1 --sweep <sweep.md>", NextStep.For(_w.Now));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task One_reason_a_local_check_could_cover_keeps_the_attempts_going()
    {
        _ = await Judged(JudgeDecision.Partial, AfterDeploy, "the empty list is not covered");

        Assert.StartsWith("start-attempt", NextStep.For(_w.Now), StringComparison.Ordinal);
    }

    private async Task<CandidateId> Judged(JudgeDecision decision, params string[] reasons)
    {
        var c1 = await _w.Candidate();
        _ = World.Ok(await _w.RunAgainst(c1));
        _ = _w.Judge.Answers(A.Verdict(decision) with { Reasons = reasons });
        _ = World.Ok(await _w.Run<JudgeCandidateRequest, JudgeCandidateResponse>(new JudgeCandidateRequest(World.State, c1)));
        return c1;
    }

    private async Task<Result<AdvanceReportResponse>> Report(CandidateId candidate)
    {
        _w.Repos.Write(SweepFile, "## Where else we checked\n\n| Surface | Variant | Status |\n|---|---|---|\n| Orders screen | web | fixed |\n\n## Prevention decision\n\nnew mechanism: analyzer\n");
        return await _w.Run<AdvanceReportRequest, AdvanceReportResponse>(new AdvanceReportRequest(World.State, candidate, Unresolved: false, SweepFile));
    }
}
