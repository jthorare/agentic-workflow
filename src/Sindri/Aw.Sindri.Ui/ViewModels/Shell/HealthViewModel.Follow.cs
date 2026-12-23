namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>One round of re-reads of the followed views (<see cref="HealthViewModel"/>, continued; #2775).</summary>
internal sealed partial class HealthViewModel
{
    /// <summary>How long a round of re-reads waits for its reads; a read still running then goes on alone, and the next round starts without it.</summary>
    internal static readonly TimeSpan RoundWait = TimeSpan.FromSeconds(1);

    /// <summary>Runs a slow background read (the setup list, the Linear changes, the reviews, the sandbox check, the map card) when its turn comes.</summary>
    /// <typeparam name="T">What the read answers.</typeparam>
    /// <param name="read">The read.</param>
    /// <returns>The read's answer.</returns>
    internal static Task<T> InTurn<T>(Func<Task<T>> read) => read();
}
