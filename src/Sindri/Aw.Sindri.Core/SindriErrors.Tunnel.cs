using Aw.Kernel;

namespace Aw.Sindri.Core;

/// <summary>The tunnel client's errors ('sindri remote connect', the app's Add host). 001 to 009 are the host side's.</summary>
public static partial class SindriErrors
{
    /// <summary>SND-REMOTE-010: this machine has no ssh to start.</summary>
    public static readonly ErrorDefinition SshMissing = new("SND-REMOTE-010", ErrorKind.Unavailable, "ssh isn't installed on this machine");

    /// <summary>SND-REMOTE-011: ssh doesn't trust the host's key. Sindri never answers that question.</summary>
    public static readonly ErrorDefinition SshHostKey = new("SND-REMOTE-011", ErrorKind.Forbidden, "ssh doesn't trust the host's key");

    /// <summary>SND-REMOTE-012: ssh couldn't log in without a prompt (no key loaded, or the host wants a password or a second factor).</summary>
    public static readonly ErrorDefinition SshLogin = new("SND-REMOTE-012", ErrorKind.Forbidden, "ssh couldn't log in");

    /// <summary>SND-REMOTE-013: ssh couldn't reach the host.</summary>
    public static readonly ErrorDefinition SshUnreachable = new("SND-REMOTE-013", ErrorKind.Unavailable, "ssh couldn't reach the host");

    /// <summary>SND-REMOTE-014: the host has no 'sindri' command.</summary>
    public static readonly ErrorDefinition RemoteSindriMissing = new("SND-REMOTE-014", ErrorKind.NotFound, "Sindri isn't installed on the host");

    /// <summary>SND-REMOTE-015: the host's Sindri isn't running. Sindri never starts it from here.</summary>
    public static readonly ErrorDefinition RemoteSindriStopped = new("SND-REMOTE-015", ErrorKind.Unavailable, "Sindri isn't running on the host");

    /// <summary>SND-REMOTE-016: remote access is off on the host.</summary>
    public static readonly ErrorDefinition RemoteAccessOff = new("SND-REMOTE-016", ErrorKind.Conflict, "Remote access is off on the host");

    /// <summary>SND-REMOTE-017: the forward didn't come up, or it stopped answering.</summary>
    public static readonly ErrorDefinition TunnelFailed = new("SND-REMOTE-017", ErrorKind.Unavailable, "The tunnel isn't answering");

    /// <summary>SND-REMOTE-018: the host refuses this machine's device token: the device was revoked there.</summary>
    public static readonly ErrorDefinition DeviceRevoked = new("SND-REMOTE-018", ErrorKind.Forbidden, "This device was revoked on the host");

    /// <summary>SND-REMOTE-019: another 'sindri remote connect' keeps this host's tunnel.</summary>
    public static readonly ErrorDefinition HostBusy = new("SND-REMOTE-019", ErrorKind.Conflict, "The host is already being connected");

    /// <summary>SND-REMOTE-020: the host was never added.</summary>
    public static readonly ErrorDefinition HostUnknown = new("SND-REMOTE-020", ErrorKind.NotFound, "No such host");

    /// <summary>SND-REMOTE-021: the hosts folder can't be read or written.</summary>
    public static readonly ErrorDefinition HostStoreUnavailable = new("SND-REMOTE-021", ErrorKind.Unavailable, "The hosts folder can't be read or written");

    /// <summary>SND-REMOTE-022: the host's Sindri answered in a shape this build can't read (an older or newer build there), or named no install id.</summary>
    public static readonly ErrorDefinition RemoteAnswerUnreadable = new("SND-REMOTE-022", ErrorKind.Invalid, "The host's Sindri answered in a shape this build can't read");

    /// <summary>SND-REMOTE-023: the name now reaches another Sindri than the one this computer paired with, or the tunnel's far end isn't that host's Sindri.</summary>
    public static readonly ErrorDefinition HostChanged = new("SND-REMOTE-023", ErrorKind.Conflict, "The host is not the Sindri this computer paired with");

    /// <summary>SND-REMOTE-024: an ssh config forward for the host holds a port the tunnel needs.</summary>
    public static readonly ErrorDefinition ForwardConflict = new("SND-REMOTE-024", ErrorKind.Conflict, "A forward in the ssh config conflicts with the tunnel");

    /// <summary>The tunnel client's codes, for <see cref="All"/>.</summary>
    private static ErrorDefinition[] EveryTunnel() =>
        [SshMissing, SshHostKey, SshLogin, SshUnreachable, RemoteSindriMissing, RemoteSindriStopped, RemoteAccessOff, TunnelFailed, DeviceRevoked, HostBusy, HostUnknown, HostStoreUnavailable, RemoteAnswerUnreadable, HostChanged, ForwardConflict];
}
