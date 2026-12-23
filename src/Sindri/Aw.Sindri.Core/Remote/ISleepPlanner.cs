namespace Aw.Sindri.Core.Remote;

/// <summary>Reads what the computer's sleep does while the remote port is open (port).</summary>
public interface ISleepPlanner
{
    /// <summary>The plan now, from the profile, the power source and the system's tools.</summary>
    /// <param name="cancellationToken">Stops the look.</param>
    /// <returns>The plan.</returns>
    ValueTask<SleepPlan> Plan(CancellationToken cancellationToken);
}
