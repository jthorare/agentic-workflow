using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

internal sealed partial class LaunchFileStore
{
    public void MarkQuotaRefused(LaunchId launch) =>
        OwnerOnly.WriteAtomically(Path.Combine(options.LaunchesDirectory, launch.Value + LaunchFiles.QuotaRefusedSuffix), "unknown"u8.ToArray());

    public bool QuotaRefused(LaunchId launch) => MarkAt(launch.Value + LaunchFiles.QuotaRefusedSuffix) is not null;

    public bool RequestSwitch(LaunchId launch)
    {
        if (!IsOpen(launch))
        {
            return false;
        }

        OwnerOnly.EnsureDirectory(options.LaunchesDirectory);
        OwnerOnly.WriteAtomically(Path.Combine(options.LaunchesDirectory, launch.Value + LaunchFiles.SwitchSuffix), "switch"u8.ToArray());
        return true;
    }

    public bool SwitchRequested(LaunchId launch) => MarkAt(launch.Value + LaunchFiles.SwitchSuffix) is not null;
}
