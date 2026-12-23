namespace Aw.Sindri.Core.Launch;

/// <summary>What became of one line offered to a session without waiting.</summary>
public enum NudgeSent
{
    /// <summary>The host took the line and Enter.</summary>
    Typed = 1,

    /// <summary>Another line is being typed into the session; nothing was typed.</summary>
    Busy,

    /// <summary>The session is gone, or the host can't type into it or could not be asked.</summary>
    NotTyped,
}
