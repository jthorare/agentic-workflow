namespace Aw.Sindri.Ui.Terminal;

/// <summary>What became of a stop.</summary>
/// <param name="Stopped">True when the agent runs no more.</param>
/// <param name="Gone">True when it had ended before the stop.</param>
/// <param name="Why">Why it was not stopped, in words; empty when nobody said.</param>
internal sealed record SessionStopAnswer(bool Stopped, bool Gone = false, string Why = "")
{
    /// <summary>A stop that ended nothing.</summary>
    /// <param name="why">Why, in words.</param>
    /// <returns>The answer.</returns>
    public static SessionStopAnswer Failed(string why) => new(Stopped: false, Why: why);
}
