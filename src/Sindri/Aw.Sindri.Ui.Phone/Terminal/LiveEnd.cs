namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>Why a live stream is over.</summary>
internal enum LiveEnd
{
    /// <summary>The socket broke.</summary>
    Dropped,

    /// <summary>The session or its pane is gone.</summary>
    Gone,

    /// <summary>The session has no terminal that can be shown.</summary>
    NoTerminal,

    /// <summary>The computer doesn't take this phone's credential any more.</summary>
    AccessEnded,

    /// <summary>Remote access is off on the computer.</summary>
    RemoteOff,

    /// <summary>The computer couldn't tell in time whether the session is there.</summary>
    NoAnswer,

    /// <summary>The computer has as many terminals open as it takes.</summary>
    TooMany,
}
