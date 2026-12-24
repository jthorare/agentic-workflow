namespace Aw.Sindri.Core.Launch;

/// <summary>
/// The capture rate of an open pane (boards spec PR 4, F5): 15 a second with focus, 5 a second on screen without focus, none off screen.
/// A capture whose screen equals the last frame sent is skipped. The decision is pure: the source does the waiting and the tmux or rex calls.
/// A tmux source with a control client also captures when the pane writes: no faster than these rates, but for a moment after a key.
/// </summary>
public static class TerminalPoll
{
    /// <summary>The captures a second of a pane with focus.</summary>
    public const int FocusedHz = 15;

    /// <summary>The captures a second of a pane on screen without focus.</summary>
    public const int VisibleHz = 5;

    /// <summary>The time between two captures, or null when the pane is off screen and capturing is paused.</summary>
    /// <param name="attention">The pane's attention.</param>
    /// <returns>The wait, or null for paused.</returns>
    public static TimeSpan? Interval(PaneAttention attention) => attention switch
    {
        PaneAttention.Focused => TimeSpan.FromSeconds(1.0 / FocusedHz),
        PaneAttention.Visible => TimeSpan.FromSeconds(1.0 / VisibleHz),
        PaneAttention.Hidden => null,
        _ => null,
    };

    /// <summary>Decides what follows one capture: whether it goes out as a frame, and how long the source waits for the next one.</summary>
    /// <param name="attention">The pane's attention when the capture ended.</param>
    /// <param name="changed">True when the captured screen differs from the last frame sent.</param>
    /// <returns>The step.</returns>
    public static TerminalPollStep Next(PaneAttention attention, bool changed) => new(changed, Interval(attention));
}
