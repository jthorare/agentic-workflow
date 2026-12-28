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
        var rows = new List<DoctorCheck>();
        var since = clock.GetTimestamp();
        var read = await During(request, "lease", () => ledger.Lease(lease, cancellationToken)).ConfigureAwait(false);
        var row = read.IsSuccess ? read.Value : null;
        var liveness = row is null ? HolderLiveness.Unknown : LeaseDecision.Liveness(row.Holder, probe.Self(), probe.Facts(row.Holder.Pid));
        Add(read.IsError ? new DoctorCheck("lease", CheckState.Fail, read.Error.Message, "check the ledger file") : DoctorRules.Lease(row, now, liveness));
        Add(DoctorRules.Ledger(await During(request, "ledger", () => ledger.Schema(cancellationToken)).ConfigureAwait(false)));
        var (viewsSchema, views, head) = await During(request, "views", () => ledger.Views(cancellationToken)).ConfigureAwait(false);
        Add(DoctorRules.Views(viewsSchema, views, head));
        var live = await During(request, "profile", () => profile.Read(cancellationToken)).ConfigureAwait(false);
        Add(DoctorRules.Profile(live));
        Add(DoctorRules.Api(await During(request, "api", () => runtime.Api(cancellationToken)).ConfigureAwait(false), row, now));
        Add(DoctorRules.Temporal(await During(request, "temporal", () => runtime.Temporal(cancellationToken)).ConfigureAwait(false)));
        foreach (var build in runtime.BuildChecks())
        {
            Add(build);
        }

        DoctorCheck[] checks = [.. rows, .. await profile.Context(live.IsSuccess ? live.Value : null, request, cancellationToken).ConfigureAwait(false)];
        return new RunDoctorResponse(checks, DoctorRules.ExitCode(checks));

        // why: these checks run one after the other, so a row's time is the time since the row before it; each is handed on at once, because the next one can take long (issue 6585)
        void Add(DoctorCheck check)
        {
            var timed = check with { ElapsedMs = (long)clock.GetElapsedTime(since).TotalMilliseconds };
            since = clock.GetTimestamp();
            rows.Add(timed);
            request.OnRow?.Invoke(timed);
        }
    }

    // why: a check is named before it starts, because some of them block before their first await (issue 6585)
    private static async ValueTask<T> During<T>(RunDoctorRequest request, string name, Func<ValueTask<T>> check)
    {
        using var named = request.Running?.Begin(name);
        return await check().ConfigureAwait(false);
    }
}
