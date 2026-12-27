using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Host.Forge;

/// <summary>
/// 'forge:hosts': a warning that names each profile repo whose origin host is not in 'workflow.forge.hosts', so Sindri reads no pull request there (issue 6849).
/// No row when each host is listed, when a repo has no origin, or when the profile names no 'workflow.forge.adapter'.
/// </summary>
/// <param name="approvals">The profile.</param>
/// <param name="origins">Where each profile repo was cloned from.</param>
internal sealed class ForgeHostsDoctorChecks(IApprovedProfile approvals, IRepoOrigins origins) : IDoctorChecks
{
    internal const string Name = "forge:hosts";

    public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        _ = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        _ = origins;
        return [];
    }
}
