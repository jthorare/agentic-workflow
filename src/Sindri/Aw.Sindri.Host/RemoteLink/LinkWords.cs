using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Host.RemoteLink;

/// <summary>Says what stopped a link, with the one command that fixes it.</summary>
internal static class LinkWords
{
    internal static Error Of(SshHost host, LinkState failed)
    {
        var said = failed.Detail ?? "no reason given";
        return failed.Failure switch
        {
            LinkFailure.KnownHostsRefused => SindriErrors.SshHostKey.With(said),   // the transport's text names the command that fixes it
            LinkFailure.HostKeyChanged => KeyChanged(host),
            LinkFailure.SavedIdentityUnreadable => SindriErrors.SshHostKey.With($"the saved identity of {host} can't be read, so nothing was sent (fix: check the host's fingerprint, then {Again(host)})"),
            LinkFailure.KeyRejected or LinkFailure.KeyRejectedAfterInstall or LinkFailure.WrongPassword or LinkFailure.PasswordsNotAllowed =>
                SindriErrors.SshLogin.With($"ssh couldn't log in to {host}: {said} (fix: load your key into the ssh agent, 'ssh-add'; a password or a second factor doesn't work here)"),
            LinkFailure.Unreachable or LinkFailure.ConnectionRefused or LinkFailure.ConnectionLost => SindriErrors.SshUnreachable.With($"couldn't reach {host}: {said} (fix: check 'ssh {host}' in a terminal)"),
            LinkFailure.SindriNotInstalled => SindriErrors.RemoteSindriMissing.With($"{host} has no 'sindri' command (fix: install Sindri there, './setup.sh' in its agentic-workflow checkout; Sindri never installs it from here)"),
            LinkFailure.SindriNotRunning => SindriErrors.RemoteSindriStopped.With($"Sindri isn't running on {host} (fix: start it there, 'ssh {host} sindri --headless'; this command never starts it)"),
            LinkFailure.RemoteOff => SindriErrors.RemoteAccessOff.With($"remote access is off on {host} (fix: run 'sindri remote on' there)"),
            LinkFailure.PortClosed => SindriErrors.TunnelFailed.With($"the remote port on {host} is closed: {said} (fix: run 'sindri remote status' there)"),
            LinkFailure.ComputerChanged => SindriErrors.HostChanged.With($"{host}: {said} (fix: {Again(host)})"),
            LinkFailure.AccessEnded => Unpaired(host),
            LinkFailure.ForwardingRefused => SindriErrors.TunnelFailed.With($"the ssh server on {host} forbids port forwards (fix: allow them there, 'AllowTcpForwarding local' in its sshd_config)"),
            LinkFailure.Cancelled or LinkFailure.Other or LinkFailure.SindriDataUnreadable or LinkFailure.SindriStarting or null => SindriErrors.TunnelFailed.With($"the tunnel to {host} didn't come up: {said}"),
            _ => SindriErrors.TunnelFailed.With($"the tunnel to {host} didn't come up: {said}"),
        };
    }

    internal static Error KeyChanged(SshHost host) => SindriErrors.SshHostKey.With(
        $"{host} has another ssh host key than when this computer paired with it, so it may be another machine (fix: if you know why, {Again(host)})");

    internal static Error Unpaired(SshHost host) =>
        SindriErrors.DeviceRevoked.With($"this computer isn't paired with {host}, or {host} ended the pairing (fix: pair by running 'sindri remote connect {host}' yourself)");

    private static string Again(SshHost host) => $"'sindri remote disconnect {host} --forget', then 'sindri remote connect {host}'";
}
