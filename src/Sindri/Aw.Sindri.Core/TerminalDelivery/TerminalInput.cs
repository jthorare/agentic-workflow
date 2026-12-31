namespace Aw.Sindri.Core.TerminalDelivery;

/// <summary>Whether a launch's terminal takes a typed line now, and why not.</summary>
public enum TerminalInput
{
    /// <summary>The terminal could not be read, so nothing says why.</summary>
    Unknown = 0,

    /// <summary>A line can be typed now.</summary>
    Ready,

    /// <summary>The agent's process is over.</summary>
    Ended,

    /// <summary>The terminal shows its history (tmux copy mode), and keys go to that.</summary>
    Scrolled,

    /// <summary>Sindri's tmux server has no session of this launch.</summary>
    Missing,
}
