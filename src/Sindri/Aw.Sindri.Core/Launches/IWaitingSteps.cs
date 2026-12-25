namespace Aw.Sindri.Core.Launches;

/// <summary>Says on Needs you that an agent step has waited long for its own background command (issue 6245). It never ends, stops or answers a session.</summary>
public interface IWaitingSteps
{
    /// <summary>Checks the tracked launches once: writes the line for one that has waited past the profile's limit, and clears it for one that went on.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>How many lines it wrote.</returns>
    public ValueTask<int> Sweep(CancellationToken cancellationToken);
}
