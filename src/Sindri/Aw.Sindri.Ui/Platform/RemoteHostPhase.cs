namespace Aw.Sindri.Ui.Platform;

/// <summary>Where one remote host's tunnel stands, in the app's own terms (the keeper's words: disconnected, connecting, connected, reconnecting, needsYou).</summary>
public enum RemoteHostPhase
{
    /// <summary>No keeper runs for the host.</summary>
    Disconnected = 0,

    /// <summary>The first connect is under way.</summary>
    Connecting = 1,

    /// <summary>The tunnel is up and the host answered.</summary>
    Connected = 2,

    /// <summary>The tunnel dropped and the keeper makes it again.</summary>
    Reconnecting = 3,

    /// <summary>The keeper stopped on something only the person can fix; the reason says what.</summary>
    NeedsYou = 4,
}
