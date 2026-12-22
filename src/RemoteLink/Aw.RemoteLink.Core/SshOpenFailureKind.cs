namespace Aw.RemoteLink.Core;

/// <summary>Why a transport couldn't open a session.</summary>
public enum SshOpenFailureKind
{
    /// <summary>The computer refused the connection.</summary>
    Refused,

    /// <summary>The network gave no route.</summary>
    Unreachable,

    /// <summary>The computer didn't answer in time.</summary>
    TimedOut,

    /// <summary>The name didn't resolve.</summary>
    NameNotFound,

    /// <summary>The trust callback said no to the host key (<see cref="SshOpenFailure.Offered"/> holds it).</summary>
    HostKeyRejected,

    /// <summary>The password was refused.</summary>
    WrongPassword,

    /// <summary>The computer takes no password sign-in.</summary>
    PasswordsNotAllowed,

    /// <summary>The computer refused the key.</summary>
    KeyRejected,

    /// <summary>Anything else; the text says what.</summary>
    Other,
}
