namespace Aw.Sindri.Host.Remote;

/// <summary>This computer's power and idle sleep (port): the system's tools, or a fake in a test.</summary>
internal interface ISleepGuard
{
    /// <summary>Whether the computer is on mains power now.</summary>
    /// <param name="cancellationToken">Stops the wait for the tool.</param>
    /// <returns>True on mains power, and when it has no battery.</returns>
    internal ValueTask<bool> OnPower(CancellationToken cancellationToken);

    /// <summary>Whether this system has the tool that <see cref="Hold"/> runs.</summary>
    internal bool CanHold { get; }

    /// <summary>Asks the system not to sleep when idle. The screen may still go dark and lock.</summary>
    /// <returns>The request, or null when this system has no tool for it.</returns>
    internal ISleepHold? Hold();
}
