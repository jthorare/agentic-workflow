using Aw.BugFix.Core.Errors;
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
            // why: a partial fix reported unresolved opens no pull request and is left in a local worktree (issue 5960)
            if (state.CurrentCandidates.FirstOrDefault(static c => c.IsPartialFix) is { } partial)
            {
                return BugFixErrors.ReportRefused.With($"{partial.Id.Value} passes the check and judge said partial; run advance report --candidate {partial.Id.Value} --sweep <sweep.md>");
            }

            store.Save(request.StateDirectory, (state with { Status = BugFixStatus.Unresolved }).Step(Phase.Report, "advance report --unresolved", clock.GetUtcNow()));
            return new AdvanceReportResponse(Phase.Report, BugFixStatus.Unresolved, Candidate: null);
        }

        var candidate = state.Find(id);
        if (candidate.IsError)
        {
            return candidate.Error;
        }

        var reports = candidate.Value.Reports();
        if (reports.IsError)
        {
            return reports.Error;
        }

        var status = reports.Value;
        if (status == BugFixStatus.Partial && state.CurrentCandidates.FirstOrDefault(static c => c.Resolves) is { } resolving)
        {
            return BugFixErrors.ReportRefused.With($"{resolving.Id.Value} resolves the ticket; report that candidate");
        }

        var sweep = request.SweepFile is { } file
            ? files.ReadText(file).Bind(SweepRule.Check)
            : BugFixErrors.SweepRefused.With("a resolved or partial report needs the sweep: pass --sweep <file> (the \"Where else we checked\" table and the Prevention decision)");
        if (sweep.IsError)
        {
            return sweep.Error;
        }

        store.Save(
            request.StateDirectory,
            (state with { Status = status, ResolvedBy = status == BugFixStatus.Resolved ? id : null }).Step(Phase.Report, $"advance report {id.Value} --sweep {request.SweepFile}", clock.GetUtcNow(), candidate.Value.Run?.Evidence));
        return new AdvanceReportResponse(Phase.Report, status, id);
    }
}
