using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Features.RunDoctor;

internal sealed class RunDoctorService(
    ILease lease, IProcessProbe probe, LedgerFacts ledger, ProfileFacts profile, RuntimeFacts runtime, TimeProvider clock)
    : IService<RunDoctorRequest, RunDoctorResponse>
{
    public async ValueTask<Result<RunDoctorResponse>> Handle(RunDoctorRequest request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var read = await ledger.Lease(lease, cancellationToken).ConfigureAwait(false);
        var row = read.IsSuccess ? read.Value : null;
        var (viewsSchema, views, head) = await ledger.Views(cancellationToken).ConfigureAwait(false);
        var live = await profile.Read(cancellationToken).ConfigureAwait(false);
        var liveness = row is null ? HolderLiveness.Unknown : LeaseDecision.Liveness(row.Holder, probe.Self(), probe.Facts(row.Holder.Pid));
        DoctorCheck[] first =
        [
            read.IsError ? new DoctorCheck("lease", CheckState.Fail, read.Error.Message, "check the ledger file") : DoctorRules.Lease(row, now, liveness),
            DoctorRules.Ledger(await ledger.Schema(cancellationToken).ConfigureAwait(false)),
            DoctorRules.Views(viewsSchema, views, head),
            DoctorRules.Profile(live),
            DoctorRules.Api(await runtime.Api(cancellationToken).ConfigureAwait(false), row, now),
            DoctorRules.Temporal(await runtime.Temporal(cancellationToken).ConfigureAwait(false)),
            .. runtime.BuildChecks(),
        ];
        foreach (var known in first)   // why: these are known in seconds, and the context rows can take much longer (issue 6585)
        {
            request.OnRow?.Invoke(known);
        }

        DoctorCheck[] checks = [.. first, .. await profile.Context(live.IsSuccess ? live.Value : null, request.OnRow, cancellationToken).ConfigureAwait(false)];
        return new RunDoctorResponse(checks, DoctorRules.ExitCode(checks));
    }
}
