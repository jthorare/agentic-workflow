namespace Aw.Sindri.Core.Remote;

/// <summary>Reads what the computer's sleep does while the remote port is open (port).</summary>
public interface ISleepPlanner
{
    /// <summary>Gets a value indicating whether this process holds idle sleep off right now. Only 'sindri serve' ever does.</summary>
    public bool Holding { get; }

    /// <summary>The plan now, from the profile, the power source and the system's tools.</summary>
    /// <param name="cancellationToken">Stops the look.</param>
    /// <returns>The plan.</returns>
    public ValueTask<SleepPlan> Plan(CancellationToken cancellationToken);
}
