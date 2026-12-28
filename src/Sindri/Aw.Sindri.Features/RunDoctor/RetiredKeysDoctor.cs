using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.RunDoctor;

/// <summary>The 'profile:retired' row: says in one line that the profile holds a key Sindri no longer reads ('sandbox.limits.sessions'). Adds no row otherwise.</summary>
internal sealed class RetiredKeysDoctor(IApprovedProfile approved) : IDoctorChecks
{
    public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        var latest = await approved.Latest(cancellationToken).ConfigureAwait(false);
        return latest is { IsSuccess: true, Value: { } loaded } && RetiredProfileKeys.For(loaded.Profile) is { } line
            ? [new DoctorCheck(RetiredProfileKeys.Name, CheckState.Warn, line, RetiredProfileKeys.Fix)]
            : [];
    }
}
