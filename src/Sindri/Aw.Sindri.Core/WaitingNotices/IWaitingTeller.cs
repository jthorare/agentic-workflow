namespace Aw.Sindri.Core.WaitingNotices;

/// <summary>One way to tell the owner that something waits (port): the desk banner, later the phone. Each gets the same batches.</summary>
public interface IWaitingTeller
{
    /// <summary>Tells the batch, or does nothing where this way is off.</summary>
    /// <param name="batch">What waits.</param>
    /// <param name="cancellationToken">Cancels the attempt.</param>
    /// <returns>Done.</returns>
    public ValueTask Tell(WaitingBatch batch, CancellationToken cancellationToken);

    /// <summary>Says at every full look how many things wait, also when nothing is new, for a way that keeps a count.</summary>
    /// <param name="waiting">How many wait now.</param>
    /// <param name="cancellationToken">Cancels the attempt.</param>
    /// <returns>Done.</returns>
    public ValueTask Still(int waiting, CancellationToken cancellationToken) => ValueTask.CompletedTask;
}
