using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Doctor;

namespace Aw.Sindri.Infrastructure.Control;

/// <summary>
/// Doctor's 'serve:priority' line (GitHub #6171): a warning while the recorded serve is in macOS's background class. It asks
/// the endpoint record for the pid and pings nothing, because a serve held back may not answer in time. No line otherwise.
/// </summary>
/// <param name="endpoint">Where serve records its pid.</param>
/// <param name="launcher">Reads the process's class.</param>
internal sealed class ServePriorityDoctorChecks(IEndpointFile endpoint, IControlPlaneLauncher launcher) : IDoctorChecks
{
    internal const string Name = "serve:priority";

    public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        var read = await endpoint.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } serve || !await launcher.InBackground(serve.Pid, cancellationToken).ConfigureAwait(false))
        {
            return [];
        }

        return [new DoctorCheck(Name, CheckState.Warn,
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"serve (pid {serve.Pid}) runs in macOS's background class, so it answers slowly or not at all while this Mac is busy"),
            "run 'sindri restart' from a terminal")];
    }
}
