namespace Aw.RemoteLink.Core;

/// <summary>The steps of a link. A view switches on this and reads the other fields of <see cref="LinkState"/> that the phase names.</summary>
public enum LinkPhase
{
    /// <summary>Nothing runs.</summary>
    Idle,

    /// <summary>Opening the connection.</summary>
    Reaching,

    /// <summary>Waits for the person to trust a host key (<see cref="LinkState.HostKey"/>).</summary>
    CheckingHostKey,

    /// <summary>Signing in.</summary>
    SigningIn,

    /// <summary>Adding the phone's key on the computer.</summary>
    InstallingKey,

    /// <summary>Reading Sindri's status on the computer.</summary>
    CheckingSindri,

    /// <summary>Pairing this phone with the computer's Sindri.</summary>
    Pairing,

    /// <summary>Opening the port and waiting for Sindri to answer through it.</summary>
    OpeningPort,

    /// <summary>The link works (<see cref="LinkState.LocalPort"/>).</summary>
    Connected,

    /// <summary>The link dropped and a new one is made (<see cref="LinkState.Attempt"/>).</summary>
    Reconnecting,

    /// <summary>The link failed (<see cref="LinkState.Failure"/>, <see cref="LinkState.Detail"/>).</summary>
    Failed,

    /// <summary>
    /// The app left the screen or just came back, and nobody has proven yet that the link still works: show it as connecting, never its data as live.
    /// It ends connected, reconnecting or failed.
    /// </summary>
    CheckingLink,
}
