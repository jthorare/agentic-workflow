using System.Globalization;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Host.Daemon;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// The 'remote' rows of 'sindri doctor' (boards PR 13): whether remote access is on, whether its loopback port answers, how many devices are paired, and on
/// macOS whether serve comes back at login (the LaunchAgent), since a closed serve is a closed remote port.
/// </summary>
/// <param name="store">The remote state and the devices.</param>
/// <param name="port">The remote port.</param>
/// <param name="answers">Whether something accepts a connection on a loopback port.</param>
/// <param name="daemon">The LaunchAgent's plist path on macOS; null on any other system.</param>
/// <param name="clock">What time it is, for a device whose 30 days ran out.</param>
/// <param name="sleep">What the computer's sleep does while the port is open.</param>
internal sealed class RemoteDoctorChecks(IPairedDeviceStore store, int port, Func<int, CancellationToken, ValueTask<bool>> answers, string? daemon, TimeProvider clock, ISleepPlanner sleep) : IDoctorChecks
{
    private const string Row = "remote";
    private const string DaemonRow = "remote:daemon";
    private const string SleepRow = "remote:sleep";

    public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        var state = await store.State(cancellationToken).ConfigureAwait(false);
        if (state.IsError)
        {
            return [new DoctorCheck(Row, CheckState.Warn, "the remote access state can't be read: " + state.Error.Message, "sindri doctor again; when it stays, sindri restart")];
        }

        if (!state.Value.Enabled)
        {
            return [new DoctorCheck(Row, CheckState.Ok, "remote access is off: someone ran 'sindri remote off' here (turn it on: sindri remote on)", Fix: null)];
        }

        var devices = await store.Devices(cancellationToken).ConfigureAwait(false);
        var live = devices.IsSuccess ? devices.Value.Count(d => d.LiveAt(clock.GetUtcNow())) : 0;
        var rows = new List<DoctorCheck>
        {
            await answers(port, cancellationToken).ConfigureAwait(false)
                ? new DoctorCheck(Row, CheckState.Ok, string.Create(CultureInfo.InvariantCulture, $"remote access is on: 127.0.0.1:{port} answers, {live} paired device(s)"), Fix: null)
                : new DoctorCheck(Row, CheckState.Warn, string.Create(CultureInfo.InvariantCulture, $"remote access is on, but 127.0.0.1:{port} doesn't answer as Sindri: serve isn't running, or another program holds the port"),
                    "start Sindri (open the app, or sindri --headless); when it runs, sindri remote status says why the port is closed"),
        };
        // why no row when it is kept awake: nothing to act on
        if (Sleeping(await sleep.Plan(cancellationToken).ConfigureAwait(false)) is { } may)
        {
            rows.Add(may);
        }

        if (daemon is not null)
        {
            rows.Add(File.Exists(daemon)
                ? new DoctorCheck(DaemonRow, CheckState.Ok, "serve starts at login (" + LaunchdPlist.Label + ")", Fix: null)
                : new DoctorCheck(DaemonRow, CheckState.Ok, "serve starts when the Sindri app opens, not at login (optional: sindri serve install-daemon)", Fix: null));
        }

        return rows;
    }

    private static DoctorCheck? Sleeping(SleepPlan plan) => plan switch
    {
        SleepPlan.KeptAwake => null,
        SleepPlan.SwitchedOff => new DoctorCheck(SleepRow, CheckState.Ok, "this computer may sleep when idle: 'remote.stayAwake' is false (keep it awake: sindri profile set remote.stayAwake true)", Fix: null),
        SleepPlan.OnBattery => new DoctorCheck(SleepRow, CheckState.Ok, "this computer may sleep when idle, because it is on battery (or the power source can't be read)", Fix: null),
        SleepPlan.NoTool => new DoctorCheck(SleepRow, CheckState.Warn, "this system has no caffeinate or systemd-inhibit, so it may sleep while remote access is on", "install systemd-inhibit, or turn automatic suspend off in the system's power settings"),
        _ => throw new ArgumentOutOfRangeException(nameof(plan), plan, message: null),
    };
}
