using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-REMOTE-001: the request on the remote port carries no device token, or one that is unknown or revoked (HTTP 401).</summary>
    public static readonly ErrorDefinition RemoteUnauthorized = new("SND-REMOTE-001", ErrorKind.Forbidden, "This device isn't paired, its pairing was revoked, or it wasn't used for 30 days (fix: on the host run 'sindri remote pair', then pair this device again)");

    /// <summary>SND-REMOTE-002: the pair code is wrong, expired, used already or replaced by a newer one.</summary>
    public static readonly ErrorDefinition RemotePairRefused = new("SND-REMOTE-002", ErrorKind.Forbidden, "That pair code doesn't pair: it is wrong, expired, used or replaced by a newer one (fix: on the host run 'sindri remote pair' for a new one)");

    /// <summary>SND-REMOTE-003: the request's Host, Origin or fetch metadata isn't a page this port served (DNS rebinding, another page on localhost).</summary>
    public static readonly ErrorDefinition RemoteOriginRefused = new("SND-REMOTE-003", ErrorKind.Forbidden, "The remote port takes requests only from its own page on a loopback address");

    /// <summary>SND-REMOTE-004: remote access is off, or its port can't be opened.</summary>
    public static readonly ErrorDefinition RemoteOff = new("SND-REMOTE-004", ErrorKind.Unavailable, "Remote access is off (fix: on the host run 'sindri remote on')");

    /// <summary>SND-REMOTE-005: too many wrong pair codes in a minute.</summary>
    public static readonly ErrorDefinition RemotePairRateLimited = new("SND-REMOTE-005", ErrorKind.RateLimited, "Too many wrong pair codes (fix: wait a minute, then type the code on the host's screen)");

    /// <summary>SND-REMOTE-006: the launchd daemon can't be installed here: not macOS, or launchctl failed.</summary>
    public static readonly ErrorDefinition RemoteDaemonUnavailable = new("SND-REMOTE-006", ErrorKind.Invalid, "The launchd daemon can't be installed");

    /// <summary>SND-REMOTE-007: no paired device has that id.</summary>
    public static readonly ErrorDefinition RemoteDeviceNotFound = new("SND-REMOTE-007", ErrorKind.NotFound, "No such paired device (fix: sindri remote status)");

    /// <summary>The remote page has no file by that name, or the request didn't come through the remote port.</summary>
    public static readonly ErrorDefinition RemotePageNotFound = new("SND-REMOTE-008", ErrorKind.NotFound, "There is no such page here");

    /// <summary>SND-REMOTE-009: the ledger can't be read, so the gate can't check the device (HTTP 503). Never 401: a client forgets its credential on 401.</summary>
    public static readonly ErrorDefinition RemoteDataUnreadable = new("SND-REMOTE-009", ErrorKind.Unavailable, "Sindri can't read its data, so it can't check this device; the pairing is kept (fix: try again; if it stays, run 'sindri doctor' on the host)");

    /// <summary>SND-REMOTE-024: Sindri just started and its remote port is still opening, so no pair code is made yet.</summary>
    public static readonly ErrorDefinition RemoteOpening = new("SND-REMOTE-024", ErrorKind.Unavailable, "The remote port is still opening (fix: run this again)");

    private static ErrorDefinition[] EveryRemote() =>
        [RemoteUnauthorized, RemotePairRefused, RemoteOriginRefused, RemoteOff, RemotePairRateLimited, RemoteDaemonUnavailable, RemoteDeviceNotFound, RemotePageNotFound, RemoteDataUnreadable, RemoteOpening];
}
