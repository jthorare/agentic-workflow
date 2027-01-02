namespace Aw.Sindri.Core.Launches;

/// <summary>Reminds the card agents that went idle without an outcome for their column's skill, and asks the person about the ones that stay idle.</summary>
public interface IIdleCardAgents
{
    /// <summary>Checks the card agents whose turn is over once.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>How many cards now wait for a person.</returns>
    public ValueTask<int> Sweep(CancellationToken cancellationToken);
}
