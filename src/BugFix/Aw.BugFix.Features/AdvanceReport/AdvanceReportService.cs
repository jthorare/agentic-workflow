using System.Globalization;
using Aw.BugFix.Core.Errors;
using Aw.BugFix.Core.Ids;
using Aw.BugFix.Core.Model;
using Aw.BugFix.Core.Ports;
using Aw.BugFix.Core.Rules;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.BugFix.Features.AdvanceReport;

internal sealed class AdvanceReportService(IStateStore store, IRunLedger ledger, IFiles files, TimeProvider clock) : IService<AdvanceReportRequest, AdvanceReportResponse>
{
    public ValueTask<Result<AdvanceReportResponse>> Handle(AdvanceReportRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult((request.Candidate is null) == request.Unresolved
            ? store.Locked(request.StateDirectory, () => ledger.NotRecovered(request.StateDirectory).Bind(_ => store.Load(request.StateDirectory)).Bind(state => Report(request, state)))
            : Results.Failure<AdvanceReportResponse>(BugFixErrors.Invalid.With("pass exactly one of --candidate <id> or --unresolved")));

    // "Resolved" and "partial" are recorded only with a passing run and that judge decision.
    private Result<AdvanceReportResponse> Report(AdvanceReportRequest request, BugFixState state)
    {
        if (state.Phase == Phase.Report)
        {
            return BugFixErrors.ReportRefused.With("already reported");
        }

        if (request.Candidate is not { } id)
        {
            return Unresolved(request, state);
        }

        var reported = Reported(state, id);
        if (reported.IsError)
        {
            return reported.Error;
        }

        var sweep = request.SweepFile is { } file
            ? files.ReadText(file).Bind(SweepRule.Check)
            : BugFixErrors.SweepRefused.With("a resolved or partial report needs the sweep: pass --sweep <file> (the \"Where else we checked\" table and the Prevention decision)");
        if (sweep.IsError)
        {
            return sweep.Error;
        }

        var (candidate, status) = reported.Value;
        store.Save(
            request.StateDirectory,
            (state with { Status = status, ResolvedBy = id }).Step(Phase.Report, $"advance report {id.Value} --sweep {request.SweepFile}", clock.GetUtcNow(), candidate.Run?.Evidence));
        return new AdvanceReportResponse(Phase.Report, status, id);
    }

    private Result<AdvanceReportResponse> Unresolved(AdvanceReportRequest request, BugFixState state)
    {
        // why: a partial fix reported unresolved opens no pull request and is left in a local worktree (issue 5960)
        if (state.CurrentCandidates.FirstOrDefault(static c => c.IsPartialFix) is { } partial)
        {
            return BugFixErrors.ReportRefused.With($"{partial.Id.Value} passes the check and judge said partial; run advance report --candidate {partial.Id.Value} --sweep <sweep.md>");
        }

        store.Save(request.StateDirectory, (state with { Status = BugFixStatus.Unresolved }).Step(Phase.Report, "advance report --unresolved", clock.GetUtcNow()));
        return new AdvanceReportResponse(Phase.Report, BugFixStatus.Unresolved, Candidate: null);
    }

    // the candidate and the status its report records
    private static Result<(Candidate Candidate, BugFixStatus Status)> Reported(BugFixState state, CandidateId id)
    {
        var candidate = state.Find(id);
        if (candidate.IsError)
        {
            return candidate.Error;
        }

        var status = candidate.Value.Reports();
        if (status.IsError)
        {
            return status.Error;
        }

        if (status.Value == BugFixStatus.Partial && PartialRefused(state, candidate.Value) is { } refused)
        {
            return refused;
        }

        return (candidate.Value, status.Value);
    }

    // why: a partial report opens a pull request, so it is the last attempt's commit and nothing in that attempt resolves the ticket (issue 5960)
    private static Error? PartialRefused(BugFixState state, Candidate candidate)
    {
        if (candidate.Attempt != state.Attempt)
        {
            return BugFixErrors.ReportRefused.With(string.Create(CultureInfo.InvariantCulture, $"{candidate.Id.Value} is from attempt {candidate.Attempt} and the last attempt is {state.Attempt}; report a candidate of the last attempt, or run advance report --unresolved"));
        }

        return state.CurrentCandidates.FirstOrDefault(static c => c.Resolves) is { } resolving
            ? BugFixErrors.ReportRefused.With($"{resolving.Id.Value} resolves the ticket; report that candidate")
            : null;
    }
}
