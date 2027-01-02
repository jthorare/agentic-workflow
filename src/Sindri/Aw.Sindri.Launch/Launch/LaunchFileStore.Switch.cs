using System.Text;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

internal sealed partial class LaunchFileStore
{
    public void MarkQuotaRefused(LaunchId launch) =>
        OwnerOnly.WriteAtomically(Path.Combine(options.LaunchesDirectory, launch.Value + LaunchFiles.QuotaRefusedSuffix), "unknown"u8.ToArray());

    public bool QuotaRefused(LaunchId launch) => MarkAt(launch.Value + LaunchFiles.QuotaRefusedSuffix) is not null;

    public bool RequestSwitch(LaunchId launch, SwitchPick? pick = null)
    {
        if (!IsOpen(launch))
        {
            return false;
        }

        OwnerOnly.EnsureDirectory(options.LaunchesDirectory);
        var lines = pick is null ? "switch" : $"switch\n{pick.Agent}\n{pick.Model}";
        OwnerOnly.WriteAtomically(SwitchPath(launch), Encoding.UTF8.GetBytes(lines));
        return true;
    }

    public bool SwitchRequested(LaunchId launch) => MarkAt(launch.Value + LaunchFiles.SwitchSuffix) is not null;

    public SwitchPick? SwitchPicked(LaunchId launch)
    {
        if (!SwitchRequested(launch))
        {
            return null;
        }

        string[] lines;
        try
        {
            lines = File.ReadAllLines(SwitchPath(launch));
        }
        catch (IOException)   // boundary: the request was taken back during the read
        {
            return null;
        }

        return lines is [_, { Length: > 0 } agent, .. var rest] ? new SwitchPick(agent, rest is [{ Length: > 0 } model, ..] ? model : null) : null;
    }

    public void CancelSwitch(LaunchId launch) => _ = OwnerOnly.TryDelete(SwitchPath(launch));

    private string SwitchPath(LaunchId launch) => Path.Combine(options.LaunchesDirectory, launch.Value + LaunchFiles.SwitchSuffix);
}
