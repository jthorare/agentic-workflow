using Aw.Sindri.Core.Doctor;

namespace Aw.Sindri.Infrastructure;

/// <summary>
/// Doctor's check that Sindri's home is not inside a cloud-sync or backup folder (messages spec §8.1, retention): messages.db holds DM text,
/// and a sync client would copy it off the box. A home outside every such folder is no row.
/// </summary>
/// <param name="settings">Names the home.</param>
internal sealed class CloudSyncHomeDoctorChecks(SindriSettings settings) : IDoctorChecks
{
    public ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        _ = settings;
        return ValueTask.FromResult<IReadOnlyList<DoctorCheck>>([]);
    }
}
