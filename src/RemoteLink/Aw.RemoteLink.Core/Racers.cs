namespace Aw.RemoteLink.Core;

/// <summary>What takes part in one race: the old link's answer and its drop, and the dial beside it when there is one.</summary>
internal sealed class Racers
{
    private readonly Task _asked;
    private readonly Task _dropped;

    internal Racers(Task asked, Task dropped)
    {
        _asked = asked;
        _dropped = dropped;
    }

    /// <summary>Gets or sets the dial that runs beside the old link.</summary>
    internal RaceDial? Dial { get; set; }

    /// <summary>Gets the new link that won, or null.</summary>
    internal LiveLink? Won { get; private set; }

    /// <summary>Gets a value indicating whether the old link has answered or died.</summary>
    internal bool OldIsDone => _asked.IsCompleted || _dropped.IsCompleted;

    /// <summary>Takes the new link when the dial has one: it stays. Its dial is over and is not closed, which would release the link.</summary>
    /// <returns>True when there is a winner.</returns>
    internal bool TakeWinner()
    {
        if (Dial is not { Live: { } won } dial)
        {
            return false;
        }

        Won = won;
        dial.Dispose();
        Dial = null;
        return true;
    }

    /// <summary>Takes the dial out of the race to go on as the reconnect's first try. One that failed already stays and is closed with the race.</summary>
    /// <returns>The dial, or null.</returns>
    internal RaceDial? HandOver()
    {
        if (Dial is not { FailedForNow: false } running)
        {
            return null;
        }

        Dial = null;
        return running;
    }

    /// <summary>Gets what ends the next wait of the race.</summary>
    /// <param name="late">The patience, or null when it was waited for.</param>
    /// <returns>The tasks.</returns>
    internal Task[] Ends(Task? late)
    {
        Task? dialling = Dial is { Outcome.IsCompleted: false } dial ? dial.Outcome : null;
        return [_asked, _dropped, .. new[] { late, dialling }.OfType<Task>()];
    }
}
