namespace Aw.RemoteLink.Core;

/// <summary>Why a link failed: one value per failure screen the phone draws.</summary>
public enum LinkFailure
{
    /// <summary>The password was refused.</summary>
    WrongPassword,

    /// <summary>The computer takes no passwords.</summary>
    PasswordsNotAllowed,

    /// <summary>The computer refused the phone's key.</summary>
    KeyRejected,

    /// <summary>The computer refused the phone's key right after the phone added it.</summary>
    KeyRejectedAfterInstall,

    /// <summary>Nothing listens for ssh there (Remote Login may be off).</summary>
    ConnectionRefused,

    /// <summary>The computer didn't answer.</summary>
    Unreachable,

    /// <summary>The computer has no 'sindri' command.</summary>
    SindriNotInstalled,

    /// <summary>Sindri isn't running on the computer.</summary>
    SindriNotRunning,

    /// <summary>Remote access is off on the computer.</summary>
    RemoteOff,

    /// <summary>The computer's host key changed.</summary>
    HostKeyChanged,

    /// <summary>Another Sindri answers behind this computer than the one this phone paired with.</summary>
    ComputerChanged,

    /// <summary>The computer ended this phone's access.</summary>
    AccessEnded,

    /// <summary>The phone was connected, the link went, and the reconnect tries ran out (<see cref="LinkRules.ReconnectTries"/>), or the phone couldn't use its key five times. With <see cref="LinkEnvironment.KeepTrying"/> only the second happens. A first connect that never reached the computer is <see cref="Unreachable"/>.</summary>
    ConnectionLost,

    /// <summary>The sign-in worked, but the computer refuses port forwards (sshd 'AllowTcpForwarding no'). A reconnect tries it as often as a Sindri that isn't running: a Sindri that restarts can look the same.</summary>
    ForwardingRefused,

    /// <summary>The person cancelled.</summary>
    Cancelled,

    /// <summary>Anything else; the detail says what.</summary>
    Other,

    /// <summary>This computer's own ssh doesn't trust the host key. Only a person in a terminal can change that. It never happens on a phone, which has no ssh program.</summary>
    KnownHostsRefused,

    /// <summary>What this phone keeps about the computer can't be read, so there is no fingerprint to compare with. Nothing was dialed.</summary>
    SavedIdentityUnreadable,

    /// <summary>Sindri on the computer can't read its own data right now. The pairing stands.</summary>
    SindriDataUnreadable,

    /// <summary>Sindri just started on the computer and its remote port is still opening. It is tried again by itself.</summary>
    SindriStarting,

    /// <summary>Remote access is on, but its port isn't open: the computer's 'sindri remote status' says why. It is tried again by itself.</summary>
    PortClosed,
}
